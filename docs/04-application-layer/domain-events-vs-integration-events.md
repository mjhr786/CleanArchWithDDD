# Domain events vs integration events

> Question this answers: *both are "events"; why have two types, who handles each, and when does each run?*
> Builds on [domain-events.md](../03-domain-layer/domain-events.md) (how the aggregate raises events). The decision records are [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) (dispatch inside the save; it supersedes the "after commit" half of [ADR-0009](../08-decision-records/adr-0009-domain-events-dispatched-after-commit.md)) and, for delivery, [outbox-pattern.md](../05-infrastructure/outbox-pattern.md).

## Context

`Order.Submit` raises [`OrderSubmitted`](../../src/Ordering.Domain/Orders/Events/OrderSubmitted.cs). Two kinds of listener care:

- code **inside Ordering** (update a read model, log, start a follow-up inside the same context), and
- other **bounded contexts** (Inventory must reserve stock: policy P1 in [event-storming.md](../01-strategic-design/event-storming.md)).

These audiences need different things. Inside the context, an event may carry rich types (`Money`, `Sku`, `OrderId`) and change whenever the model does. Across contexts, an event is a **published contract**: other teams code against it, so it carries primitives and changes only deliberately.

## Decision

| | Domain event | Integration event |
|---|---|---|
| Example | [`OrderSubmitted`](../../src/Ordering.Domain/Orders/Events/OrderSubmitted.cs) | [`OrderSubmittedIntegrationEvent`](../../src/Shared.Contracts/Ordering/OrderSubmittedIntegrationEvent.cs) |
| Lives in | Domain, `.Events` namespace | the `Shared.Contracts` project, shared by both contexts ([ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md); the second context is described in [bounded-context-integration.md](../07-integration/bounded-context-integration.md)) |
| Raised by | The aggregate, inside a behaviour method | A domain-event **handler**, inside the save (it writes an outbox row; delivery comes later) |
| Payload | Domain types (`Money`, `Sku`, `OrderId`) | **Primitives only** (`Guid`, `string`, `decimal`, `int`) plus `EventId` |
| Audience | This bounded context | Other contexts / external systems |
| Delivered through | In-process [`DomainEventDispatcher`](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs) | Port [`IIntegrationEventPublisher`](../../src/Ordering.Application/Abstractions/IIntegrationEventPublisher.cs) (the adapter decides: our [`OutboxIntegrationEventPublisher`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs) writes an outbox row; a poller delivers it) |
| Can change freely? | Yes, with the domain model | No: versioned, additive changes |

### The flow

```mermaid
sequenceDiagram
    participant H as SubmitOrderCommandHandler
    participant O as Order aggregate
    participant U as UnitOfWork decorator
    participant DB as OrderingDbContext
    participant D as DomainEventDispatcher
    participant E as OrderSubmittedEventHandler
    participant P as IIntegrationEventPublisher (outbox)
    participant PR as OutboxProcessor (later)
    H->>O: Submit(limits, now)
    O-->>O: Raise(OrderSubmitted)
    H-->>U: Result.Success
    U->>DB: CommitAsync() -> SaveChangesAsync()
    DB->>D: DispatchAsync(events of tracked aggregates)
    D->>E: HandleAsync(OrderSubmitted)
    E->>E: translate to OrderSubmittedIntegrationEvent
    E->>P: PublishAsync(...)  (adds an outbox row, no save)
    DB->>DB: ONE transaction: UPDATE order + INSERT outbox row
    PR->>PR: later: deliver the row to the bus, mark it processed
```

1. The aggregate **raises** the domain event and nothing else happens (it is just a list).
2. The handler returns; the unit-of-work decorator **commits**. Inside `SaveChangesAsync`, the DbContext **dispatches** the events to the handlers *before* writing anything, so whatever they add (the outbox row) is saved in the **same transaction** as the order. An event is therefore never announced for a change that was rolled back, and a change is never saved without its announcement. Asserted at the Application level by [`UnitOfWork_dispatches_events_inside_the_commit_before_it_completes`](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorTests.cs) and, against a real transaction, by [OutboxTests](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs).
3. Zero, one or many [`IDomainEventHandler<T>`](../../src/Ordering.Application/Messaging/IDomainEventHandler.cs) run. Most domain events have **no handler yet** (`OrderLineAdded` has no cross-context meaning), and that is normal: raising an event costs nothing. Today only `OrderSubmitted` and `OrderCancelled` have handlers ([OrderSubmittedEventHandler](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs), [OrderCancelledEventHandler](../../src/Ordering.Application/Orders/EventHandlers/OrderCancelledEventHandler.cs)), the two with an Inventory policy.
4. The handler **maps by hand** to an integration event and hands it to the publisher port. This mapping is the anti-corruption seam: `Sku` becomes `string`, `Money` becomes `decimal` plus `Currency` code, `OrderId` becomes `Guid`. Tested in [`OrderSubmitted_is_translated_into_an_integration_event_made_of_primitives`](../../tests/Ordering.Application.UnitTests/Orders/QueryAndEventHandlerTests.cs).
5. After the commit, the [`OutboxProcessor`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs) delivers the row to the bus, at least once.

### What happens when a handler fails

The handler runs **inside** the transaction, so a failure aborts the whole command: [`DomainEventDispatcher`](../../src/Ordering.Application/Messaging/DomainEventDispatcher.cs) lets the exception propagate, nothing has been written yet, and the order stays as it was ([`When_a_domain_event_handler_throws_neither_the_aggregate_change_nor_an_outbox_message_is_persisted`](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs)). The price is that handlers must be cheap and must only do things that roll back; see the rule in [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md).

## Why

- **Evolution.** Rename `Sku.Value`, split `Money`, add a field to `OrderSubmitted`: nothing outside Ordering notices, because the integration event is a separate, hand-mapped type. With one shared type, every internal refactor is a breaking change for other teams.
- **Safety.** A domain event carrying domain objects must never be serialized onto a bus: you would publish your internals (and, later, personal data).
- **Different reliability needs.** In-process handlers share a lifetime with the request. Integration events cross process boundaries and must survive crashes, retries and duplicates, which is the publisher's problem, not the domain's.

(Earlier, [domain-events.md](../03-domain-layer/domain-events.md) said we might reuse one record for both. We now have both types, so the cost of the split is visible and small.)

## Alternatives considered

- **Publish the domain event itself on the bus.** Fewer types; couples every consumer to the model, leaks internals.
- **Publish inside the aggregate method.** The domain would need a bus; events could be published for changes that later fail to save.
- **Dispatch after commit and log failures** (our first version, ADR-0009). Simple, but a crash between commit and publish loses the event. Replaced once the outbox existed.
- **Domain events as the integration mechanism for everything** (one event type, one bus). Fine for a modular monolith with one team; here we want the bounded contexts to stay separable.

## Trade-offs

- **The dual-write gap is closed, at a price.** The integration event is a row saved with the order, so a crash can no longer lose it; it can only delay it. Delivery is **at least once** and handlers run inside the transaction (see [outbox-pattern.md](../05-infrastructure/outbox-pattern.md)).
- Consumers must tolerate **duplicates** and **reordering**: that is why `EventId` exists and why event-storming hot spot H1 demands idempotent handlers.
- More types to maintain, and a hand-written mapping per event. Deliberate: that mapping is the contract.

## What would change in production

- A message broker adapter behind the bus, schema versioning (`OrderSubmittedIntegrationEvent` v1 and v2 side by side), retry with back-off and a dead-letter store with a replay tool (the outbox already stops retrying after `MaxRetries` and keeps the poison row).
- Metrics on dispatch time and on outbox age; alerts on poison messages.

## Common mistakes

- **Publishing integration events from inside the aggregate or the command handler**, outside the transaction that records the change.
- **Reusing the domain event as the integration event** and then being unable to rename anything.
- **Putting business decisions in a domain-event handler** (see event-storming: "the handler should translate and call, not decide").
- **Assuming exactly-once delivery.** Nothing here provides it; design consumers to be idempotent.
- **Calling the broker (or any external service) from a domain-event handler.** It runs inside the transaction; if the save then fails, the message is already out. Write an outbox row and let the processor deliver.
- **Saving inside a handler** (`SaveChangesAsync`): that commits the order before the other handlers ran and splits the transaction.

## Exercise for the reader

1. Add an integration event for `OrderShipped` that a (future) Notification context would consume. What goes in it, what must *not* go in it (hint: nothing from the shipping address), and which test names the contract?
2. Simulate the failure: register a domain-event handler for `OrderSubmitted` that throws (see the helper in [OutboxTests](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs)). What does the caller see and what is the state of the order and of the outbox table? Then do the same thing in your head for the previous design (publish after commit) and compare.
3. Version it: Inventory asks for the SKU's `ProductId` as well. Add it to `OrderSubmittedIntegrationEvent` without breaking an existing consumer. Why is "add a field" safe and "rename a field" not?

## Related documents

[Domain events](../03-domain-layer/domain-events.md) · [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [ADR-0009](../08-decision-records/adr-0009-domain-events-dispatched-after-commit.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
