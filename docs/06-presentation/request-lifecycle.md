# The life of one request: `POST /api/v1/orders/{id}/submit`

> This is the most useful page in the repository. Read it with the code open: every step names the file, the layer it belongs to and the architecture rule that keeps it honest.
> Related: [thin-endpoints-fat-domain.md](thin-endpoints-fat-domain.md), [error-handling-and-problem-details.md](error-handling-and-problem-details.md), [idempotency.md](idempotency.md), [observability.md](observability.md), [outbox-pattern.md](../05-infrastructure/outbox-pattern.md), [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md).

## Context

A request to submit an order crosses **every layer and almost every pattern in this repository**: middleware, an endpoint filter, a dispatcher, three decorators, a handler, a repository, an aggregate, a domain event, a transaction, an outbox row, and (later, in another loop) a background publisher. This page follows one request, with the header `Idempotency-Key: K`, through all of them.

```text
POST /api/v1/orders/9f3c.../submit
Idempotency-Key: K
X-Correlation-ID: demo-123
```

Assumed state: a `Draft` order with one line and a shipping address, and an unused key `K`.

## The diagram

Colours of the layers: **Api** (presentation, composition root), **Application** (use cases), **Domain** (rules), **Infrastructure** (adapters). Numbers match the walkthrough below.

```mermaid
sequenceDiagram
    actor Client
    box rgb(255,243,224) Api (presentation)
        participant MW as CorrelationId + RequestLogging middleware
        participant EH as Exception handler
        participant IF as IdempotencyFilter
        participant EP as SubmitOrder endpoint
    end
    box rgb(227,242,253) Application
        participant CD as CommandDispatcher
        participant LD as Logging decorator
        participant VD as Validation decorator
        participant UD as UnitOfWork decorator
        participant H as SubmitOrderCommandHandler
        participant EVH as OrderSubmittedEventHandler
    end
    box rgb(232,245,233) Domain
        participant O as Order aggregate
    end
    box rgb(243,229,245) Infrastructure
        participant IS as EfIdempotencyStore
        participant R as OrderRepository
        participant UOW as EfUnitOfWork
        participant DB as OrderingDbContext + SQLite
        participant OB as OutboxIntegrationEventPublisher
    end

    Client->>MW: 1. POST submit (Key K, X-Correlation-ID demo-123)
    MW->>MW: 2. accept or create correlation id, open log scope, log "started"
    MW->>EH: 3. next() (wrapped in try/catch by the exception handler)
    EH->>IF: 4. route matched, orderId bound, endpoint filters start
    IF->>IS: 5. BeginAsync(K, hash of POST path + body)
    IS->>DB: INSERT IdempotencyKeys (K) -> claim won
    IS-->>IF: Started
    IF->>EP: 6. next()
    EP->>CD: 7. SendAsync(SubmitOrderCommand(orderId))
    CD->>LD: 8. handler wrapped: Logging( Validation( UnitOfWork( handler ) ) )
    LD->>VD: 9. start stopwatch, call inner
    VD->>VD: 10. SubmitOrderCommandValidator (shape only)
    VD->>UD: 11. no failures, call inner
    UD->>H: 12. call the handler
    H->>R: 13. GetByIdAsync(orderId)
    R->>DB: SELECT order + lines
    R-->>H: Order (rebuilt, tracked)
    H->>O: 14. Submit(limits, now)
    O->>O: state machine, lines, address, limit checks
    O-->>H: Success, OrderSubmitted event raised on the aggregate
    H-->>UD: 15. Result.Success (nothing saved yet)
    UD->>UOW: 16. CommitAsync()
    UOW->>DB: 17. SaveChangesAsync()
    DB->>EVH: 18. dispatch OrderSubmitted BEFORE writing
    EVH->>OB: 19. PublishAsync(OrderSubmittedIntegrationEvent)
    OB->>DB: Add(OutboxMessage), no save
    DB->>DB: 20. bump Version, ONE transaction: UPDATE Orders WHERE Version = old, INSERT OutboxMessages, COMMIT
    DB-->>UOW: saved (or concurrency exception -> ConcurrencyConflict)
    UOW-->>UD: Result.Success
    UD-->>LD: 21. Result.Success
    LD-->>EP: 22. log outcome + duration, return Result
    EP->>CD: 23. read back: QueryAsync(GetOrderByIdQuery)
    CD-->>EP: OrderDto (read side, no aggregate loaded)
    EP-->>IF: 24. 200 + OrderResponse (manual mapping)
    IF->>IS: 25. capture response, CompleteAsync(K, status, body)
    IF-->>EH: 26. StoredResponseResult
    EH-->>MW: 27. no exception, pass through
    MW-->>Client: 28. 200, X-Correlation-ID: demo-123, log "finished in N ms"

    Note over DB,OB: 29. LATER, in the background (OutboxProcessor): poll, deliver, mark processed
```

If a step fails, the same path is followed back up with a failure instead (see "Branches" below).

## Walkthrough

Each step names **the file**, **the layer** and **the rule** (an architecture test or a design rule) it respects. "Rule" links to the test that enforces it.

### In the Api: before the use case

1. **The request arrives and the route is chosen.** Kestrel hands it to the framework; implicit routing selects the endpoint `…/{orderId:guid}/submit` registered by [EndpointRegistration](../../src/Ordering.Api/Endpoints/EndpointRegistration.cs) (group `/api/v{version:apiVersion}/orders`, version 1 read from the URL by the versioning package configured in [ApiServiceCollectionExtensions](../../src/Ordering.Api/Composition/ApiServiceCollectionExtensions.cs)). *Layer:* Api. *Rule:* the pipeline is wired in one place, `UseApi()`; [Program.cs](../../src/Ordering.Api/Program.cs) holds no logic.
2. **Correlation id.** [CorrelationIdMiddleware](../../src/Ordering.Api/Observability/CorrelationIdMiddleware.cs) accepts `demo-123` (or generates one), stores it, adds the response header, and opens the log scope. [RequestLoggingMiddleware](../../src/Ordering.Api/Observability/RequestLoggingMiddleware.cs) logs "started". *Layer:* Api. *Rule:* nothing sensitive is logged (no body, no query, no headers), covered by [ProblemDetailsTests](../../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs) for the id and by review for the content. See [observability.md](observability.md).
3. **Exception handler.** `UseExceptionHandler()` wraps everything below it. It only does work if something throws: then [GlobalExceptionHandler](../../src/Ordering.Api/Http/GlobalExceptionHandler.cs) logs the exception with the scope's correlation id and answers a generic 500. *Layer:* Api. *Rule:* bugs are exceptions and are handled once ([ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)); no stack trace leaves in non-Development ([test](../../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs): `An_unexpected_exception_is_a_500_that_leaks_nothing`).
4. **Binding and the endpoint filter pipeline.** `orderId` is parsed from the route (a malformed Guid never matches the `:guid` constraint). The endpoint filters attached in `SubmitOrder.Map` now run, outermost first. *Layer:* Api (framework). *Rule:* the endpoint declares its filter in one line, so the handler body stays free of cross-cutting code.
5. **Idempotency, claim.** [IdempotencyFilter](../../src/Ordering.Api/Idempotency/IdempotencyFilter.cs) sees `Idempotency-Key: K`, validates it, hashes `POST /api/v1/orders/{id}/submit` plus the bound contracts, and calls `IIdempotencyStore.BeginAsync`. [EfIdempotencyStore](../../src/Ordering.Infrastructure/Persistence/Idempotency/EfIdempotencyStore.cs) does one `INSERT` whose primary key is `K`; if the database accepts it, we own the key. *Layers:* the filter is Api; the port [IIdempotencyStore](../../src/Ordering.Application/Abstractions/IIdempotencyStore.cs) is Application; the adapter is Infrastructure. *Rules:* Api does not touch the database ([`Api_does_not_touch_the_database_directly`](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs)); the store has no provider-specific code ([ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs)). If the key already exists the filter replays or rejects here and **the rest of this walkthrough never runs** ([idempotency.md](idempotency.md)).
6. **The endpoint is called.** [SubmitOrder.Handle](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs) is a static method with route value, dispatchers and `CancellationToken`. *Layer:* Api. *Rule:* [ApiLayerTests](../../tests/Ordering.Architecture.Tests/ApiLayerTests.cs): no Domain type in its signature, no database, no repository.

### In the Application: the use case

7. **Build the command, call the dispatcher.** `new SubmitOrderCommand(orderId)` ([SubmitOrder.cs](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs)) goes to `ICommandDispatcher.SendAsync`. The endpoint builds a plain record from primitives and cannot choose which handler runs. *Layer:* Api calling Application. *Rule:* endpoints depend on the dispatcher interface only (`ForbiddenDependencies.ForEndpoints` excludes the ports and repositories).
8. **Dispatch and decorate.** [CommandDispatcher](../../src/Ordering.Application/Messaging/CommandDispatcher.cs) resolves the one handler for this command from the container and wraps it in the decorators from [Pipelines](../../src/Ordering.Application/Messaging/Pipelines.cs): `Logging( Validation( UnitOfWork( handler ) ) )`. *Layer:* Application. *Rule:* the order is decided in exactly one place and each position is justified by a test ([DecoratorOrderTests](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs)); Application has no reference to a DI container ([`Application_does_not_depend_on_Infrastructure_Api_EfCore_AspNet_or_Sqlite`](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs)).
9. **Logging decorator (outermost).** [LoggingCommandDecorator](../../src/Ordering.Application/Messaging/Decorators/LoggingDecorators.cs) starts a stopwatch. It is outermost so it also sees requests that validation rejects and commits that fail.
10. **Validation decorator.** [ValidationCommandDecorator](../../src/Ordering.Application/Messaging/Decorators/ValidationDecorators.cs) runs [SubmitOrderCommandValidator](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs), which checks **shape only** ("id is not empty"). Failures become `ValidationFailed` with a per-field list. *Rule:* business rules are not validated here; they belong to the aggregate ([validation-strategy.md](../04-application-layer/validation-strategy.md)).
11. **Unit-of-work decorator (innermost).** [UnitOfWorkCommandDecorator](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs) calls the handler first and commits afterwards, only on success.
12. **The handler.** [SubmitOrderCommandHandler](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs) orchestrates: load, one domain call, return. *Rule:* "handlers orchestrate, aggregates decide" ([use-cases-and-handlers.md](../04-application-layer/use-cases-and-handlers.md)).
13. **Load the aggregate.** `IOrderRepository.GetByIdAsync` is implemented by [OrderRepository](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs): one `SELECT` for the order and its lines, rebuilt through EF's private constructors and field access, tracked by the request's `DbContext`. *Layers:* the interface is in the Domain ([ADR-0006](../08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md)); the adapter is Infrastructure. *Rules:* repositories return aggregates, never `IQueryable` ([`Repositories_and_read_adapters_never_expose_IQueryable`](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs)); provider code stays in `SqliteSpecific`.

### In the Domain: the rule

14. **The aggregate decides.** `order.Submit(limits.Current, clock.UtcNow)` ([Order.cs](../../src/Ordering.Domain/Orders/Order.cs)) fires the state machine (`Draft -> Submitted`), checks INV-ORD-01/04/10 (lines, limit, address) and on success sets the status and **raises** `OrderSubmitted` on itself. Nothing is saved and nobody is told yet. A rule violation is returned as `Result.Failure(...)`. *Layer:* Domain. *Rules:* no setters or public fields ([`Entities_and_value_objects_have_no_public_setters_or_init_accessors`](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs)); events live in an `Events` namespace; the Domain depends on nothing ([`Domain_does_not_depend_on_…`](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs)).
15. **Back in the handler.** The handler returns `Result.Success`. Still nothing has been written.

### Commit: one transaction, events inside it

16. **Commit.** The unit-of-work decorator calls `IUnitOfWork.CommitAsync`, implemented by [EfUnitOfWork](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs). It is the one place that converts `DbUpdateConcurrencyException` into the Application error `ConcurrencyConflict`. *Rule:* EF exceptions never leave Infrastructure.
17. **`SaveChangesAsync`.** [OrderingDbContext](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) detects changes, collects the events raised by the tracked aggregates, and **before writing anything**…
18. …dispatches `OrderSubmitted` to its in-process handlers through [DomainEventDispatcher](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs). This is the design decision of [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md): a handler that throws aborts the command with nothing saved.
19. **Policy P1: tell Inventory.** [OrderSubmittedEventHandler](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs) starts the [`OrderFulfillmentProcess`](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs), which stores its state and translates the domain event into a primitives-only `OrderSubmittedIntegrationEvent` (a [Shared.Contracts](../../src/Shared.Contracts/Ordering/OrderSubmittedIntegrationEvent.cs) record) and calls `IIntegrationEventPublisher`. Inventory's reply later confirms or cancels the order asynchronously ([saga-and-eventual-consistency.md](../07-integration/saga-and-eventual-consistency.md)). The adapter, [OutboxIntegrationEventPublisher](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs), only **adds an `OutboxMessage` row to the same `DbContext`**; it does not save and does not touch a broker. *Rule:* handlers only do work that can be rolled back ([domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md)).
20. **One transaction.** The context bumps the `Version` concurrency token ([SqliteVersionTokens](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs)) and calls the single `base.SaveChangesAsync`: `UPDATE Orders … WHERE Id = @id AND Version = @old`, `INSERT INTO OutboxMessages …`, `COMMIT`. All or nothing, so there is never an order change without its outbox row, nor the other way round ([outbox-pattern.md](../05-infrastructure/outbox-pattern.md), [optimistic-concurrency.md](../05-infrastructure/optimistic-concurrency.md)). If someone else changed the order since step 13, the `UPDATE` matches 0 rows and the whole save fails. *Rule:* SQLite-specific code is in `SqliteSpecific`, carries the marker comment ([`Every_type_in_SqliteSpecific_carries_the_PROVIDER_SPECIFIC_marker_comment`](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs)).
21. **Unwinding.** `Result.Success` travels up through the unit-of-work decorator, then the validation decorator.
22. **Logging decorator** writes the outcome and duration (through the `IApplicationLogger` port, adapted by [MicrosoftApplicationLogger](../../src/Ordering.Api/Composition/MicrosoftApplicationLogger.cs)) and returns the result to the endpoint.

### Back in the Api: the response

23. **Read back.** [`RespondWithOrderAsync`](../../src/Ordering.Api/Http/ResultHttpExtensions.cs) sends `GetOrderByIdQuery` through the **query** dispatcher (logging and validation only, no unit of work). [GetOrderByIdQueryHandler](../../src/Ordering.Application/Orders/Queries/GetOrderById.cs) uses [OrderReadRepository](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs): a no-tracking projection straight into `OrderDto`, **no aggregate is loaded** ([ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md)). *Rule:* query handlers do not depend on the domain model ([`Query_handlers_do_not_depend_on_the_domain_model…`](../../tests/Ordering.Architecture.Tests/NamespaceConventionTests.cs)).
24. **Map to the contract.** [OrderMappings](../../src/Ordering.Api/Contracts/OrderMappings.cs) turns the `OrderDto` into an `OrderResponse` by hand; `Results.Ok(...)`. *Rule:* contracts hold no Domain types ([ApiLayerTests](../../tests/Ordering.Architecture.Tests/ApiLayerTests.cs), [ContractExposureTests](../../tests/Ordering.Api.IntegrationTests/ContractExposureTests.cs)).
25. **Idempotency, store the answer.** Back in the filter, `CaptureAsync` runs the endpoint's result into a buffer. A `200` is final, so `CompleteAsync` stores status, content type, location and body against `K` (a `5xx` or `409` would release the claim instead).
26. The filter returns a [StoredResponseResult](../../src/Ordering.Api/Idempotency/StoredResponseResult.cs) that writes exactly what was stored, so the first answer and every replay are identical.
27. **The exception handler** has nothing to do and the response passes through.
28. **The response leaves.** `X-Correlation-ID` is added when the response starts; [RequestLoggingMiddleware](../../src/Ordering.Api/Observability/RequestLoggingMiddleware.cs) logs "finished with 200 in N ms".

### Later, somewhere else

29. **The outbox processor.** Seconds later the background [OutboxProcessor](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs) polls for unprocessed rows, oldest first, deserializes the payload through the type registry, hands it to `IIntegrationEventBus` ([InMemoryMessageBus](../../src/Shared.Messaging/InMemoryMessageBus.cs), standing in for a real broker), and marks the row processed. Delivery is at-least-once; consumers deduplicate on `EventId` with an inbox. If it stops, [OutboxLagHealthCheck](../../src/Ordering.Infrastructure/Health/OutboxLagHealthCheck.cs) turns `/health/ready` to Degraded, then Unhealthy ([observability.md](observability.md)). *Rule:* Infrastructure does not depend on the Api ([`Infrastructure_does_not_depend_on_Api_or_AspNet`](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs)).

## Branches: the same path with a failure

| Where it goes wrong | What happens | Response |
|---|---|---|
| Step 5: key already used, same request | Filter replays the stored response; steps 6-24 do not run | stored status + `Idempotency-Replayed: true` |
| Step 5: key used for a different request | `IdempotencyKeyReuse` | 422 |
| Step 10: empty `orderId` etc. | `ValidationFailed` carrying fields; handler and database not reached | 400 with `errors` |
| Step 12/13: no such order | `OrderNotFound` | 404 |
| Step 14: rule violated (empty, no address, over limit, wrong state) | `Result.Failure(OrderErrors...)`; the unit-of-work decorator **does not commit**; the scope is discarded | 422 or 409 per the table |
| Step 20: somebody else saved first | `DbUpdateConcurrencyException` becomes `ConcurrencyConflict`; the transaction rolled back **including the outbox row** | 409 |
| Any step: an exception (a bug, database down) | propagates to the exception handler; the idempotency claim is released | 500, no internals |

Every `Result.Failure` reaches the client through the same two functions: [`ToHttpResult`](../../src/Ordering.Api/Http/ResultHttpExtensions.cs) and [ProblemFactory](../../src/Ordering.Api/Http/ProblemFactory.cs), using the table in [error-handling-and-problem-details.md](error-handling-and-problem-details.md).

## Why it is built this way

- **Each layer does one kind of thing.** The Api translates, the Application orchestrates, the Domain decides, Infrastructure performs. You can follow any bug to a layer by asking "which kind of thing went wrong?".
- **Cross-cutting concerns are wrappers**, not code in the middle: correlation and logging are middleware, idempotency is an endpoint filter, validation, logging and the transaction are decorators. The handler and the aggregate read as pure business code.
- **Failure is a value until it is a bug.** Between steps 10 and 20 expected failures travel as `Result`s through ordinary returns; only the unexpected uses the exception path.
- **The transaction is the only place events leave the aggregate**, and it also writes the outbox row, which is how "order changed" and "Inventory will be told" become one fact.

## Alternatives considered

| Alternative | Why not |
|---|---|
| Endpoint calls the repository and the aggregate directly | Fewer files, but the use case cannot be reused or tested without HTTP, and every endpoint re-implements load/save ([thin-endpoints-fat-domain.md](thin-endpoints-fat-domain.md)). |
| MediatR pipeline instead of the explicit dispatcher | Same shape, hidden registration, licence; the explicit version can be stepped through ([ADR-0007](../08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)). |
| Save in the handler, publish after | The dual-write problem ([outbox-pattern.md](../05-infrastructure/outbox-pattern.md)). |
| Idempotency as middleware | It would run for every endpoint, and cannot see the bound request contracts; a filter is opt-in per endpoint. |

## Trade-offs

- **Many hops for a simple action.** About 25 calls to change one status. That is the price of separating concerns; it pays back the first time you add a cross-cutting rule (say, authorization) and touch one place.
- The idempotency write is a **separate, earlier transaction** (see [idempotency.md](idempotency.md)).
- The read-back adds one query so the client gets the new state in one round trip.
- Step 13 loads the whole aggregate (order and lines). Fine for aggregates this small; a very large aggregate would argue for a different boundary ([aggregates-and-consistency-boundaries.md](../03-domain-layer/aggregates-and-consistency-boundaries.md)).

## Common mistakes

- Reading `HttpContext` (or anything about HTTP) in a handler or the Domain. The Application never learns it is behind a web API.
- Saving inside a handler "because it is simpler". Then the decorator commits again, events fire twice, and a failed commit is invisible to the pipeline.
- Putting a business rule in the validator because the check "is just an if". If it needs the aggregate's state or a business term, it is not shape.
- Catching `DbUpdateConcurrencyException` in the handler. The adapter already did, once.
- Adding a decorator without placing it deliberately in `Pipelines`: the order is a design decision with consequences (step 9).
- Assuming the outbox row means the event was delivered. It means it **will be** delivered, eventually, at least once.

## Exercise for the reader

1. Run the API and send the submit request twice with the same `Idempotency-Key`. Trace the second one on the diagram: at which step does it stop, and which later steps does the application log prove were skipped?
2. Make `OrderSubmittedEventHandler` throw. Re-run [ProblemDetailsTests](../../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs) and [IdempotencyTests](../../tests/Ordering.Api.IntegrationTests/IdempotencyTests.cs). At which step does the exception originate, what does the client see, and why is the order still `Draft` afterwards?
3. Add a fourth decorator that measures how long the commit takes. Where in [Pipelines](../../src/Ordering.Application/Messaging/Pipelines.cs) must it go to measure *only* the commit, and which existing test file shows how to prove your placement?
4. Find the one line in the whole walkthrough where two services would disagree about "what happened" if the outbox did not exist. Which step is it, and what is written in step 20 instead?

## Related documents

[Idempotency: making a retried POST safe](idempotency.md) · [Observability: correlation ids, logs and health checks](observability.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [Thin endpoints, fat domain](thin-endpoints-fat-domain.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
