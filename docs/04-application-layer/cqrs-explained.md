# CQRS explained: what we did, what more exists, and when not to

> Question this answers: *what does "CQRS" mean in this codebase, what would full CQRS or event sourcing add, and when should I not use any of it?*
> Builds on [use-cases-and-handlers.md](use-cases-and-handlers.md). The decision record is [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md).

## Context

An `Order` aggregate is designed for one job: **protecting invariants while it changes**. That is why it is small, loads whole, and hides its state behind behaviour. Screens ask a different question: *"show me this customer's orders, 20 per page, with totals"*. Answering it by loading 20 aggregates (each with all its lines) and mapping them is slow, and it bends the aggregate (extra getters, lazy loading, "just one more property") to serve display needs.

**CQRS (Command Query Responsibility Segregation)** is the decision to give those two jobs **two models**: one for changing state, one for reading it.

## Decision: lightweight CQRS, one database

| | Write side (commands) | Read side (queries) |
|---|---|---|
| Entry | [`ICommandDispatcher`](../../src/Ordering.Application/Messaging/ICommandDispatcher.cs) | [`IQueryDispatcher`](../../src/Ordering.Application/Messaging/IQueryDispatcher.cs) |
| Pipeline | Logging, Validation, **UnitOfWork** | Logging, Validation (no unit of work) |
| Model | The `Order` aggregate | DTOs: [`OrderDto`](../../src/Ordering.Application/Orders/Dtos/OrderDto.cs), [`OrderSummaryDto`](../../src/Ordering.Application/Orders/Dtos/OrderSummaryDto.cs), [`PagedResult<T>`](../../src/Ordering.Application/Orders/Dtos/PagedResult.cs) |
| Port | `IOrderRepository` (Domain) | [`IOrderReadRepository`](../../src/Ordering.Application/Abstractions/IOrderReadRepository.cs) (Application) |
| Handlers | [Orders/Commands](../../src/Ordering.Application/Orders/Commands/) | [`GetOrderById`](../../src/Ordering.Application/Orders/Queries/GetOrderById.cs), [`ListOrdersForCustomer`](../../src/Ordering.Application/Orders/Queries/ListOrdersForCustomer.cs) |
| Returns | `Result<Guid>` / `Result<Unit>` | `Result<DTO>` |
| Invariants | Yes, all of them | None: nothing is changed |

```mermaid
flowchart LR
    API[Api endpoint]
    API -- "SendAsync(command)" --> CD[CommandDispatcher]
    API -- "QueryAsync(query)" --> QD[QueryDispatcher]
    CD --> CH[Command handler]
    CH --> AGG[("Order aggregate")]
    CH --> REPO["IOrderRepository<br/>(loads whole aggregate)"]
    QD --> QH[Query handler]
    QH --> READ["IOrderReadRepository<br/>(returns DTOs)"]
    REPO --> DB[(Same database)]
    READ --> DB
```

Three rules make this real instead of a diagram:

1. **Queries never load aggregates.** A query handler's only collaborator is the read port. An [architecture test](../../tests/Ordering.Architecture.Tests/Rules/ApplicationRules.cs) (`QueryHandlersDependingOnTheDomain`) fails the build if a query handler depends on *any* domain type, with a deliberately bad handler proving it can fail ([`BadQueryHandler`](../../tests/Ordering.Architecture.Tests/Fixtures/BadApplicationTypes.cs)).
2. **The read port returns finished DTOs.** The adapter ([`OrderReadRepository`](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs)) projects straight from SQL to `OrderDto`, skipping the aggregate. The DTOs are the API contract: primitives only, enforced by the same rules class (`ContractTypesExposingDomainTypes`).
3. **Commands do not return read models.** They return an id or `Unit`. If the client needs the new state, it queries. This keeps the write side free of display concerns.

Commands return `Result` and queries return `Result<DTO>`, but a query cannot fail for business reasons: its only expected failure is "not found" (`OrderNotFound`), and an empty list is a successful empty page.

## What full CQRS would add

Our two models share **one database and one schema**, so reads are always consistent with writes. Going further means going *physically* separate:

- **A separate read store**, shaped for screens (denormalized tables, a document store, a search index), updated by **projections** that listen to events. Reads scale independently and can be fast and flat.
- **Eventual consistency.** After `SubmitOrder` returns, the read store may not show the order yet. The UI must tolerate it ("your order is being processed"), and tests need to wait or poll.
- **Rebuildable read models.** Throw the projection away and recreate it from history.

**Event sourcing** is a further, independent step: instead of storing the *current state* of an order and raising events as a side effect, you store the **events as the source of truth** (`OrderDraftStarted`, `OrderLineAdded`, ...) and rebuild the order by replaying them. It adds a complete audit trail, "what did this order look like on Tuesday?", and natural projections; it costs you event versioning forever, snapshotting for long streams, ordinary SQL no longer answering "which orders contain SKU X", and a steep learning curve. Our aggregate already raises exactly the events such a store would persist, which is why the later step would be possible, but we deliberately do **not** take it.

## When NOT to use CQRS (or event sourcing)

- **CRUD-shaped parts of the system.** If a screen edits a row and reads it back, two models are overhead.
- **Small team, small domain, no read/write imbalance.** The lightweight form here costs little; the full form costs a lot.
- **When users need to read their own writes immediately** and you cannot afford to explain eventual consistency.
- **When nobody can operate it.** A projection that falls behind silently is a new class of production incident.
- **Event sourcing specifically:** when you merely want an audit log (write an audit table), or when the domain's questions are mostly "what is the current state?".

Our position: take the cheap 80% (separate read port and DTOs, no aggregate loading for reads, two pipelines) because it keeps the aggregate pure, and stop there.

## Alternatives considered

- **One repository for both** (`GetByIdAsync` returns `Order`, map to DTO in the handler). Simplest; but each read pays the aggregate-loading cost and the pressure to add display getters to `Order` never stops.
- **Expose `IQueryable<Order>`** to query handlers. Flexible, and leaks EF/SQLite into Application, which [CLAUDE.md](../../CLAUDE.md) forbids.
- **Separate read database from day one.** Correct at large scale; here it would add synchronization, which this teaching app does not need.

## Trade-offs

- Two code paths to keep in step: adding a field to the order screen means touching the DTO and the projection, not only the aggregate.
- Same database means a heavy read can still slow writes (a real system would add a replica or a read store).
- Duplicated knowledge in small doses: `OrderDto.Status` is a string while the aggregate uses an enum. That is intentional (the contract must not change when the enum is renamed) but it must be mapped by hand.

## Common mistakes

- **"CQRS means two databases and a message bus."** It means two *models*. Storage can be shared.
- **Loading the aggregate "just to read one field"** inside a query handler.
- **Returning the aggregate (or a DTO with domain value objects in it) from a read port.** The contract rule catches it.
- **Putting business rules in the read side** (for example hiding cancelled orders by a rule only the query knows). If the rule matters, it is a domain concept (a specification).
- **Letting a command handler return a full DTO** "for convenience", coupling the write side to the read model.
- **Reaching for event sourcing because "we already have domain events".** Raising events is cheap; making them the source of truth is a lifestyle.

## Exercise for the reader

1. The read side needs an `OrdersByStatus` screen ("all Submitted orders, oldest first"). Which pieces do you add: a query, a validator, a handler, a read-port method, a DTO? Which do you **not** touch (hint: the `Order` aggregate)? Write the query and its validator tests, with `FakeReadRepository` from [Fakes.cs](../../tests/Ordering.Application.UnitTests/Support/Fakes.cs).
2. Sketch, on paper, an `OrderTimeline` projection that listens to the domain events and stores one row per event. How would it behave if an event is delivered twice? What does "rebuild" mean for it?
3. Name two features of this app where you would **refuse** to add CQRS, and why.

## Related documents

[Use cases and handlers](use-cases-and-handlers.md) · [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
