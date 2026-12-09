# Domain events

> Question this answers: *what is a domain event, why does the aggregate only **collect** them, and why are they dispatched later?*
> Builds on [event-storming.md](../01-strategic-design/event-storming.md), where the events and the policies that react to them were discovered.

## Context

When an order is submitted, other things must happen: Inventory reserves stock, a read model updates, the customer is e-mailed. If `Order.Submit` called all of them directly, the Order would depend on Inventory, e-mail and the database, and one failing e-mail would roll back the order. We want the order to say **"this happened"** and let others react, without the order knowing who they are.

## Decision

1. **A domain event is an immutable fact in the past tense**, a `sealed record` implementing [`IDomainEvent`](../../src/Ordering.Domain/Abstractions/IDomainEvent.cs), living in an `.Events` namespace next to its aggregate ([architecture test](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) enforces the namespace). Ours, in [Orders/Events](../../src/Ordering.Domain/Orders/Events/): `OrderDraftStarted`, `OrderLineAdded`, `OrderLineQuantityChanged`, `OrderLineRemoved`, `ShippingAddressSet`, `OrderSubmitted`, `OrderConfirmed`, `OrderShipped`, `OrderCancelled`.
2. **The aggregate raises events, it never dispatches them.** [`AggregateRoot<TId>`](../../src/Ordering.Domain/Abstractions/AggregateRoot.cs) keeps a private list, exposes it read-only (`DomainEvents`) and offers `ClearDomainEvents()`. `Order` calls the protected `Raise(...)` right after a successful state change.
3. **Raised is not dispatched.**

| Moment | Who | What |
|---|---|---|
| **Raised** | the aggregate, inside the behaviour method | adds the event to its in-memory list, in the same step as the state change |
| **Dispatched** | the unit-of-work adapter ([`OrderingDbContext.SaveChangesAsync`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs), [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) | after the whole command succeeded and the save starts, reads `DomainEvents`, hands each to its handlers *before writing*, writes everything in one transaction, then calls `ClearDomainEvents()` |

4. **Events carry the data their consumers need, and no more.** `OrderSubmitted` carries `OrderId`, `CustomerId`, the lines as `SubmittedLine(Sku, Quantity)`, the total, and the time, which is exactly what Inventory needs to reserve stock (policy P1 in [event-storming.md](../01-strategic-design/event-storming.md)), and no prices or product names.
5. **Time comes in as an argument** (`DateTimeOffset now`). The Domain never calls `DateTime.UtcNow`, so tests are deterministic: [DomainEventTests](../../tests/Ordering.Domain.UnitTests/Orders/DomainEventTests.cs) compares whole events with `Be(new OrderConfirmed(order.Id, Now))`. See [ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md).
6. **A rejected action raises nothing, and a no-op raises nothing.** Setting the same quantity again succeeds without an event (tested).

```csharp
// inside Order.Confirm
Status = next.Value;                         // 1. change state (after every check passed)
Raise(new OrderConfirmed(Id, now));          // 2. record the fact; nothing else happens yet
return Result.Success();
```

## Why

- **Decoupling.** `Order` has no reference to Inventory, mailers or message buses; the dependency rule ([clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md)) would forbid it anyway.
- **Atomicity.** If events were dispatched inside the behaviour, handlers would run against an order that might still fail validation or fail to save. Collecting first and dispatching during the save (before anything is written, and rolled back with it if the save fails, [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) means **events describe things that really happened**.
- **Language.** Event names are ubiquitous-language facts a business person recognises ("Order submitted").
- **Testability.** Asserting on `DomainEvents` needs no mocks or infrastructure.

## Alternatives considered

- **Handlers called directly from the aggregate.** Couples the aggregate to everything.
- **Dispatch immediately when raised (in-process, synchronous).** Handlers see uncommitted data; a handler exception corrupts the command.
- **.NET `event` / `EventHandler`.** Event subscriptions are references with a lifetime and are invisible to persistence.
- **MediatR notifications.** Excluded by [CLAUDE.md](../../CLAUDE.md); we wrote a small explicit [`DomainEventDispatcher`](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs).
- **Derive events by diffing before/after state.** Possible (event sourcing flavours), but loses the *intent* ("cancelled" vs "status changed to 5").

## Trade-offs

- Domain events are dispatched in-process, inside the save and before the commit ([ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)), so they are **not** a delivery guarantee to other contexts. Cross-context messages use a separate, primitive-only integration event written to the transactional [outbox](../05-infrastructure/outbox-pattern.md) in the same transaction and published by a background worker, so a crash between commit and publish loses nothing.
- Handlers must be **idempotent** (events may be delivered twice) and tolerate **eventual consistency**: Inventory learns of a submit slightly later.
- Event contracts become a public API between contexts: renaming a property later is a breaking change, so we keep them small.
- **Domain events vs integration events:** these are *domain* events, inside Ordering. Events sent to other contexts are mapped to separate, versioned **integration events** so internal refactors don't break consumers; see [domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md).

## Common mistakes

- Naming events as commands (`SubmitOrder`) or CRUD (`OrderUpdated`) instead of facts (`OrderSubmitted`).
- Raising an event before the state change is safe, then failing, so there is an event for something that never happened.
- Putting the whole aggregate inside an event (consumers couple to your internals).
- Doing the side effect (send e-mail) inside the aggregate.
- Forgetting to clear events after dispatch, so a second save re-publishes them.
- Mutable events or events that reference live entities rather than IDs and values.

## Exercise for the reader

1. The `OrderTimeline` read model in [event-storming.md](../01-strategic-design/event-storming.md) should show *who* cancelled an order (customer, support, or the system after a failed stock reservation). Which event needs a new field, and what would you call it? Add it with a test.
2. Write a test showing that calling `Cancel` twice raises exactly **one** `OrderCancelled`. Which code path rejects the second call, and what does it return?
3. Sketch (on paper) how an outbox table would store `OrderSubmitted`: columns, serialization, and how a worker would mark it processed. What happens if the worker crashes after publishing but before marking?

## Related documents

[Event storming: Ordering (big picture)](../01-strategic-design/event-storming.md) · [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) · [ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md) · [Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
