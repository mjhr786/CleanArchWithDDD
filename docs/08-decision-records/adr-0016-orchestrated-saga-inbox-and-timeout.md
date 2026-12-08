# ADR-0016: An explicit orchestrated saga, an inbox per context, and a timeout that cancels

**Status:** Accepted.

Related: [OrderFulfillmentProcess.cs](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs), [OrderFulfillmentState.cs](../../src/Ordering.Application/Fulfillment/OrderFulfillmentState.cs), [InboxIntegrationEventHandler.cs](../../src/Ordering.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs), [EfInbox.cs](../../src/Ordering.Infrastructure/Persistence/Inbox/EfInbox.cs), [EfInbox.cs (Inventory)](../../src/Inventory.Infrastructure/Persistence/Inbox/EfInbox.cs), [FulfillmentTimeoutService.cs](../../src/Ordering.Infrastructure/Messaging/FulfillmentTimeoutService.cs), [InMemoryMessageBus.cs](../../src/Shared.Messaging/InMemoryMessageBus.cs), [saga-and-eventual-consistency.md](../07-integration/saga-and-eventual-consistency.md), [inbox-idempotency.md](../07-integration/inbox-idempotency.md).

## Context

Submitting an order now needs a reservation from another context, and no transaction spans both. The conversation can lose, duplicate or reorder messages, and the other side may never answer.

## Decision

1. **Orchestration, in one class.** `OrderFulfillmentProcess` (Ordering.Application) with a persisted `OrderFulfillmentState` (order id, status, started on, last updated on, correlation id) owns the conversation. Its methods return what to do next; business rules stay in the `Order` aggregate (the process never decides, it asks the aggregate and sends the next message). Domain-event handlers and integration-message handlers are one-line calls into it.
2. **At-least-once delivery, no ordering assumed**; consumers are idempotent through an **inbox**: a row per processed message id (primary key = the unique constraint), written **in the same transaction** as the handler's changes. A duplicate is a no-op; two consumers racing on one id are separated by the primary key, the loser's whole transaction rolls back and the message is redelivered and then skipped.
3. **Late/out-of-order messages converge** instead of throwing: `StockReserved` for an order that is no longer waiting triggers a fresh, idempotent release; `OrderCancelled` before `OrderSubmitted` ends with nothing reserved.
4. **Timeout:** a background job (`FulfillmentTimeoutService`, interval and timeout configurable, time from `IClock`) **cancels** orders still waiting after `Fulfillment:ReservationTimeout` (default 2 min) with status `TimedOut`, and a reservation that arrives later is released.
5. The bus is a `Channel<T>` with explicit `DrainAsync` so tests deliver deterministically without delays.

## Why

- A saga scattered over handlers cannot be read or tested as a story; one class can, and its transition table is its documentation ([state diagram](../07-integration/saga-and-eventual-consistency.md)).
- Inbox-in-the-same-transaction is the only way "handled" and "recorded as handled" cannot disagree.
- Cancel (not "needs attention") for timeouts, because adding a saga-only status to `Order` would pollute the domain, and cancellation is safe: stock that was reserved late is given back.

## Alternatives considered

- **Choreography** (each context reacts to the other's events, no coordinator): fewer moving parts for two steps, but the end-to-end rules end up nowhere. See the comparison in the saga doc.
- **Dedup in memory or by a unique business key only:** forgets on restart; and the business key alone does not cover messages without one.
- **Distributed transaction / two-phase commit:** not available across independent databases and not what we want to teach.
- **"Needs attention" status + manual resolution:** right for money-moving flows; listed under production changes.

## Trade-offs

- The Order is `Submitted` for a while: eventual consistency leaks into the API (clients poll or subscribe).
- The inbox grows forever without a cleanup job (not written).
- The in-memory bus is not durable: a crash loses queued messages. The outbox keeps the *publishing* side safe; a restart would need the processor to re-send unprocessed rows (it does) but consumer-side failures after "processed" rely on retries within the process.

## Common mistakes

- Recording the inbox row in a separate transaction from the handler's changes.
- Making the handler throw for an unexpected state: the bus will redeliver forever. Late messages need a defined outcome.
- Timing out by `Task.Delay` in the flow instead of storing `StartedOn` and comparing to the clock.

## What would change in production

A durable broker with a dead-letter queue and per-key ordering, inbox cleanup, "needs attention" with an operator workflow and alerts, and a timeout job that takes a lease so only one instance runs it.

## Exercise for the reader

Add a `Refund` step after `OrderCancelled`. Which new state does `OrderFulfillmentState` need, and which existing message must now be treated as idempotent on the Payment side?

## Related documents

[Saga and eventual consistency: submitting an order](../07-integration/saga-and-eventual-consistency.md) · [Inbox and idempotent consumers](../07-integration/inbox-idempotency.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
