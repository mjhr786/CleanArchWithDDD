# Cheat sheet: every pattern in one table

Pattern → why it exists → where to read it in this repo → the smell when it is misused. Deeper explanations are linked from the [index](README.md); decisions in the [ADR index](08-decision-records/README.md).

## Domain

| Pattern | Purpose | Where it lives | Smell when misused |
|---|---|---|---|
| **Entity** | Identity that persists while attributes change | [Entity.cs](../src/Ordering.Domain/Abstractions/Entity.cs), [OrderLine.cs](../src/Ordering.Domain/Orders/OrderLine.cs) | Equality by all fields; public setters |
| **Value object** | A concept defined by its values; self-validating, immutable | [Money.cs](../src/Ordering.Domain/Shared/Money.cs), [Sku.cs](../src/Ordering.Domain/Shared/Sku.cs), [Quantity.cs](../src/Ordering.Domain/Shared/Quantity.cs) | Primitives passed around instead (`decimal price, string currency`) |
| **Strongly typed id** | Make swapped ids a compile error ([ADR-0017](08-decision-records/adr-0017-strongly-typed-ids.md)) | [OrderId.cs](../src/Ordering.Domain/Orders/OrderId.cs) | Typed ids leaking into HTTP or integration contracts |
| **Aggregate root** | The consistency boundary; the only door in ([ADR-0018](08-decision-records/adr-0018-small-aggregates-reference-by-id.md)) | [Order.cs](../src/Ordering.Domain/Orders/Order.cs), [StockItem.cs](../src/Inventory.Domain/Stock/StockItem.cs) | Huge graph; object references to other aggregates; public child collections |
| **Invariant** | A rule that is always true after every operation | `INV-ORD-nn` in [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md), checked in `Order` | Rule enforced in a handler or controller instead |
| **State machine** | Legal status transitions in one table | [OrderStateMachine.cs](../src/Ordering.Domain/Orders/OrderStateMachine.cs) | `if (status == ...)` scattered everywhere |
| **Domain event** | "Something happened" inside one context | [Events/](../src/Ordering.Domain/Orders/Events/OrderSubmitted.cs), [AggregateRoot.cs](../src/Ordering.Domain/Abstractions/AggregateRoot.cs) | Events used as commands; handlers that call a broker |
| **Domain service** | A rule that spans several objects, with no natural home | [OrderPricingPolicy.cs](../src/Ordering.Domain/Orders/OrderPricingPolicy.cs), [StockReservationService.cs](../src/Inventory.Domain/Reservations/StockReservationService.cs) | A "manager" class holding all logic while entities are bags of data |
| **Specification** | A named, reusable, testable query/rule | [Specification.cs](../src/Ordering.Domain/Abstractions/Specification.cs), [OpenOrderSpecification.cs](../src/Ordering.Domain/Orders/Specifications/OpenOrderSpecification.cs) | One-use specs; an expression the database cannot translate |
| **Result** | Expected failures as values ([ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)) | [Result.cs](../src/Ordering.Domain/Results/Result.cs), [Error.cs](../src/Ordering.Domain/Results/Error.cs) | Exceptions for "not found"; `Result` for programming errors; ignored results |
| **Repository interface in the Domain** | A collection-like port for aggregates ([ADR-0006](08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md)) | [IOrderRepository.cs](../src/Ordering.Domain/Orders/IOrderRepository.cs) | `IQueryable` out of the repository; one repository per table |
| **Outside values as arguments** | Time, limits and prices enter as parameters ([ADR-0004](08-decision-records/adr-0004-outside-values-enter-as-arguments.md)) | [OrderLimits.cs](../src/Ordering.Domain/Orders/OrderLimits.cs), `now` parameters on `Order` | `DateTime.UtcNow` or a service call inside an aggregate |

## Application

| Pattern | Purpose | Where it lives | Smell when misused |
|---|---|---|---|
| **Command / handler** | One use case = one request type + one handler ([ADR-0007](08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)) | [AddOrderLine.cs](../src/Ordering.Application/Orders/Commands/AddOrderLine.cs) | Handlers holding business rules; a handler calling another handler |
| **Dispatcher** | Visible replacement for a mediator library | [CommandDispatcher.cs](../src/Ordering.Application/Messaging/CommandDispatcher.cs) | Reflection magic nobody can step through |
| **Decorator pipeline** | Cross-cutting concerns around handlers, order defined once | [Pipelines.cs](../src/Ordering.Application/Messaging/Pipelines.cs), [UnitOfWorkCommandDecorator.cs](../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs) | Same ordering rule duplicated; business logic in a decorator |
| **Validation (three levels)** | Shape in Application, existence in the handler, rules in the Domain | [validation-strategy.md](04-application-layer/validation-strategy.md), [InputChecks.cs](../src/Ordering.Application/Validation/InputChecks.cs) | The same rule written in all three places |
| **Port / adapter** | Application states what it needs; Infrastructure provides it | [Abstractions/](../src/Ordering.Application/Abstractions/IClock.cs) | Ports named after the technology |
| **Unit of work** | Commit everything one command changed, atomically | [IUnitOfWork.cs](../src/Ordering.Application/Abstractions/IUnitOfWork.cs), [EfUnitOfWork.cs](../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs) | Several `SaveChanges` in one command |
| **Lightweight CQRS / read model** | Queries read DTOs, never aggregates ([ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md)) | [IOrderReadRepository.cs](../src/Ordering.Application/Abstractions/IOrderReadRepository.cs), [OrderReadRepository.cs](../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs) | A query handler that loads an aggregate |
| **Domain events before commit** | The handler's writes join the same transaction ([ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) | [DomainEventDispatcher.cs](../src/Ordering.Application/Messaging/DomainEventDispatcher.cs), [OrderingDbContext.cs](../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) | Calling a broker or e-mail from a domain-event handler |
| **Integration event** | A stable, primitive-only message for other contexts | [Shared.Contracts](../src/Shared.Contracts/IntegrationEvent.cs), [OrderSubmittedEventHandler.cs](../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs) | Publishing the domain event class itself |
| **Saga / process manager** | Run a multi-step, cross-context conversation explicitly ([ADR-0016](08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md)) | [OrderFulfillmentProcess.cs](../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs), [OrderFulfillmentState.cs](../src/Ordering.Application/Fulfillment/OrderFulfillmentState.cs) | Flow scattered over handlers; saga deciding business rules |
| **Retry on conflict** | Re-run a command that lost an optimistic race | [ConcurrencyRetryCommandDecorator.cs](../src/Inventory.Application/Messaging/Decorators/ConcurrencyRetryCommandDecorator.cs) | Retrying business failures or exceptions; unlimited retries |

## Infrastructure and messaging

| Pattern | Purpose | Where it lives | Smell when misused |
|---|---|---|---|
| **Persistence ignorance** | Domain has no EF types | [persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md), [Configurations/](../src/Ordering.Infrastructure/Persistence/Configurations/OrderConfiguration.cs) | EF attributes or `virtual` properties in the Domain |
| **Optimistic concurrency** | Detect lost updates without locks ([ADR-0020](08-decision-records/adr-0020-manual-version-concurrency-token.md)) | [SqliteVersionTokens.cs](../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs) | EF exceptions reaching the Application; forgetting to bump on child changes |
| **Provider isolation** | SQLite-only code in one marked namespace | [SqliteSpecific/](../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs), [ProviderIsolationTests.cs](../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) | Provider types in Application or Domain |
| **Transactional outbox** | Atomic "change + message" ([ADR-0019](08-decision-records/adr-0019-transactional-outbox.md)) | [OutboxIntegrationEventPublisher.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs), [OutboxProcessor.cs](../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs) | Publishing in the handler; marking processed before sending |
| **Inbox** | Idempotent consumers ([ADR-0022](08-decision-records/adr-0022-inbox-for-idempotent-consumers.md)) | [InboxIntegrationEventHandler.cs](../src/Ordering.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs), [EfInbox.cs](../src/Ordering.Infrastructure/Persistence/Inbox/EfInbox.cs) | Recording the id in a separate transaction; no unique key |
| **Message bus** | Asynchronous delivery behind an abstraction | [IIntegrationEventBus.cs](../src/Shared.Messaging/IIntegrationEventBus.cs), [InMemoryMessageBus.cs](../src/Shared.Messaging/InMemoryMessageBus.cs) | Assuming order or exactly-once |
| **Anti-corruption layer** | Translate another model at the boundary ([ADR-0021](08-decision-records/adr-0021-anti-corruption-layer-for-catalog-prices.md)) | [CatalogTranslator.cs](../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs) | External DTOs used inside handlers |
| **Contracts project** | The published language between contexts ([ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md)) | [Shared.Contracts](../src/Shared.Contracts/IntegrationEvent.cs) | Behaviour or domain types in it |
| **Modular monolith** | Enforced boundaries, one deployable ([ADR-0023](08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md)) | [ModularMonolithTests.cs](../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs) | A shared database or shared domain types |
| **Health checks** | Liveness without checks; readiness = database + outbox lag | [OutboxLagHealthCheck.cs](../src/Ordering.Infrastructure/Health/OutboxLagHealthCheck.cs) | Liveness that calls the database |

## Presentation

| Pattern | Purpose | Where it lives | Smell when misused |
|---|---|---|---|
| **Thin endpoint** | Bind, dispatch, map; nothing else | [AddOrderLine.cs](../src/Ordering.Api/Endpoints/Orders/AddOrderLine.cs) | `if` statements about business state |
| **ProblemDetails (RFC 9457)** | One error shape and one status table ([ADR-0012](08-decision-records/adr-0012-error-mapping-and-problem-details.md)) | [ErrorHttpMapping.cs](../src/Ordering.Api/Http/ErrorHttpMapping.cs), [ProblemFactory.cs](../src/Ordering.Api/Http/ProblemFactory.cs) | Ad-hoc `Results.BadRequest("...")` |
| **Idempotency key** | Safe retries of `POST` ([ADR-0013](08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md)) | [IdempotencyFilter.cs](../src/Ordering.Api/Idempotency/IdempotencyFilter.cs) | Key without a unique constraint; no payload fingerprint |
| **Composition root** | The one place that wires everything | [Program.cs](../src/Ordering.Api/Program.cs) | Service locator calls in handlers |

## Testing the structure

| Pattern | Purpose | Where it lives | Smell when misused |
|---|---|---|---|
| **Architecture test** | The dependency rule as a failing test | [Ordering.Architecture.Tests](../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs) | A rule never proven to fail (see [RuleSelfTests.cs](../tests/Ordering.Architecture.Tests/RuleSelfTests.cs)) |
| **Fakes over mocks** | Hand-written fakes show the contract | [Fakes.cs](../tests/Ordering.Application.UnitTests/Support/Fakes.cs) | A mock setup longer than the code under test |
| **Deterministic distributed tests** | Explicit steps and a fake clock instead of waiting | [FlowFactory.cs](../tests/Integration.Tests/Support/FlowFactory.cs) | `Task.Delay` in a test |
| **Docs tests** | Docs must point at real files and types | [Docs.Tests](../tests/Docs.Tests/DocumentationLinkTests.cs) | Docs that drifted from the code |

## Related documents

[Docs index](README.md) · [ADR index](08-decision-records/README.md) · [When not to use DDD](09-when-not-to-use-ddd.md) · [Exercises](11-exercises.md) · [Interview questions](14-interview-questions.md) · [Keeping docs honest](12-keeping-docs-honest.md)
