# ADR-0009: Domain events are dispatched after commit; integration events are separate contracts

**Status:** Partly superseded by [ADR-0010](adr-0010-domain-events-dispatched-before-commit.md) (decisions 1 and 2: dispatch moved inside the save, and handler failures now abort the command). Decisions 3 and 4 still stand. Kept unchanged below as the record of what we first decided and why we outgrew it: the "dual-write gap" it describes is what the [outbox](../05-infrastructure/outbox-pattern.md) closes.

Related: [UnitOfWorkCommandDecorator.cs](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs), [DomainEventDispatcher.cs](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs), [OrderSubmittedEventHandler.cs](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs), [domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md), [domain-events.md](../03-domain-layer/domain-events.md).

## Context

[domain-events.md](../03-domain-layer/domain-events.md) decided that aggregates only **collect** events and the Application layer dispatches them later. Three questions remained: *when* exactly, *what happens when a handler fails*, and *what do other bounded contexts receive*.

## Decision

1. **Dispatch happens after the commit.** The [`UnitOfWorkCommandDecorator`](../../src/Ordering.Application/Messaging/Decorators/UnitOfWorkCommandDecorator.cs) runs the handler; if the result is a success it **dequeues** the events from the tracked aggregates (clearing them there), **commits**, then **dispatches**. A failed result commits nothing and dispatches nothing; an exception from the handler or the commit propagates and dispatches nothing.
2. **Handler failure after commit is logged, not thrown.** `DomainEventDispatcher` catches an exception from one handler, logs it with the handler and event names, and carries on. Cancellation is not swallowed.
3. **Integration events are separate types** in *Ordering.Application.IntegrationEvents*: primitives only, with `EventId` and `OccurredAt`. A domain-event handler maps by hand and publishes through the `IIntegrationEventPublisher` port. Handlers exist only where another context has a policy: `OrderSubmitted` (P1) and `OrderCancelled` (P4).
4. Handlers run **in registration order, one after another**, inside the request's scope (the command's HTTP request waits for them).

## Why

- **Events describe what really happened.** Dispatching before the commit could announce an order that then fails to save.
- **The caller's answer matches the database.** Once committed, the command succeeded; reporting failure because an e-mail handler threw would invite a retry that double-applies the command (or fails confusingly).
- **Integration events as contracts** let the domain model change without breaking other teams ([domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md)).
- **Dequeue before commit** guarantees an event can only be dispatched once from this unit of work, even if a handler throws.

## Alternatives considered

- **Dispatch before the commit, in the same transaction.** Right for same-database reactions that must be atomic with the command; wrong for publishing externally. Not needed yet; can be added as a second phase in the decorator.
- **Publish from the command handler.** Handlers would need the publisher and the ordering knowledge; every handler would have to get it right.
- **Rethrow handler exceptions.** Honest about the failure, but turns a committed command into an apparent failure.
- **Transactional outbox now.** The correct end state, and a bigger step (a table, a poller, serialization) that belongs with the Infrastructure phase.
- **EF `SaveChanges` override that dispatches.** Hides dispatch inside persistence code; harder to test and to reason about.

## Trade-offs

- **At-most-once publishing, with a gap.** A crash after commit and before publish loses the event; a failing publisher loses it too (logged only). Inventory would never reserve stock for that order, and event-storming hot spot H3 (an order stuck in Submitted) is the visible symptom.
- Handlers add latency to the request.
- A handler that writes to the same database would need its own commit; ours do not.
- Handler failures are visible only in logs for now.

## What would change in production

- **Transactional outbox** (the standard fix): save integration events in the same transaction as the aggregate, publish from a background worker, de-duplicate in consumers by `EventId`. The `IIntegrationEventPublisher` port is unchanged; its adapter writes to the outbox.
- Retry with back-off and a dead-letter table; alerts on dead letters.
- A timeout policy for orders stuck in Submitted (hot spot H3).
- Optionally dispatch some domain events *before* commit when a reaction must be atomic with the change.

## Common mistakes

- Dispatching events from inside the aggregate or before saving.
- Forgetting to clear events after dispatch, so a later save re-publishes them (this design clears on dequeue).
- Assuming exactly-once delivery and writing non-idempotent consumers.
- Letting a domain-event handler decide business rules; it should translate and call.
- Swallowing the failure *without* logging it.

## Related documents

[Domain events vs integration events](../04-application-layer/domain-events-vs-integration-events.md) · [Domain events](../03-domain-layer/domain-events.md) · [ADR-0010](adr-0010-domain-events-dispatched-before-commit.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
