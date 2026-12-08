# Saga and eventual consistency: submitting an order

Submitting an order now changes two databases, owned by two contexts. There is no transaction across them, so the system is **eventually consistent**: for a short time Ordering says `Submitted` while Inventory has or has not reserved. A **saga** is the way to make that gap safe.

Decision record: [ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md) (and [ADR-0014](../08-decision-records/adr-0014-all-or-nothing-stock-reservation.md) for the reservation itself).

## The process

The coordinator is [`OrderFulfillmentProcess`](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs); its persisted state is [`OrderFulfillmentState`](../../src/Ordering.Application/Fulfillment/OrderFulfillmentState.cs) (order id, status, `StartedOn`, `LastUpdatedOn`, correlation id). Every box below is a **separate transaction**; the arrows are messages through outbox → bus → inbox.

### Happy path

```mermaid
sequenceDiagram
    participant C as Client
    participant O as Ordering
    participant B as Bus
    participant I as Inventory
    C->>O: POST submit
    Note over O: tx 1: order Submitted + process AwaitingReservation + outbox(OrderSubmitted)
    O-->>C: 200 (order is Submitted)
    O->>B: outbox processor publishes OrderSubmitted
    B->>I: deliver
    Note over I: tx 2: inbox row + StockItems reserved + StockReservation + outbox(StockReserved)
    I->>B: outbox processor publishes StockReserved
    B->>O: deliver
    Note over O: tx 3: inbox row + order Confirmed + process Completed
```

### Failure with compensation (insufficient stock)

```mermaid
sequenceDiagram
    participant O as Ordering
    participant B as Bus
    participant I as Inventory
    O->>B: OrderSubmitted (lines A x1, B x5)
    B->>I: deliver
    Note over I: line A fits, line B does not.<br/>Two-pass check: NOTHING is changed.<br/>Stored: reservation Failed(B, InsufficientStock)
    I->>B: StockReservationFailed(reason, sku)
    B->>O: deliver
    Note over O: order Cancelled with the reason<br/>(compensation inside Ordering), process Failed
```

Inventory's compensation ("partially reserved stock is released") is *internal*: because the reservation is all-or-nothing in one transaction ([ADR-0014](../08-decision-records/adr-0014-all-or-nothing-stock-reservation.md)), the first line is never left reserved ([test](../../tests/Integration.Tests/FulfillmentFlowTests.cs): `When_the_second_line_cannot_be_reserved_the_first_line_is_not_left_reserved`).

### Late cancellation

```mermaid
sequenceDiagram
    participant C as Client
    participant O as Ordering
    participant B as Bus
    participant I as Inventory
    Note over O,I: order already Confirmed, stock reserved
    C->>O: cancel
    Note over O: tx: order Cancelled + outbox(OrderCancelled)
    O->>B: OrderCancelled
    B->>I: deliver
    Note over I: tx: release (idempotent), stock available again
```

### Timeout

```mermaid
sequenceDiagram
    participant J as Timeout job
    participant O as Ordering
    participant B as Bus
    participant I as Inventory
    Note over O: order stuck in AwaitingReservation since T0
    J->>O: now - StartedOn > ReservationTimeout? (IClock)
    Note over O: order Cancelled "no reply", process TimedOut, outbox(OrderCancelled)
    O->>B: OrderCancelled
    B->>I: release
    Note over I: if a StockReserved was already on its way,<br/>Ordering gets it later and answers with another OrderCancelled (idempotent release)
```

We chose **cancel** rather than a "needs attention" status: `Order` should not grow a status that exists only for the saga, and cancelling is safe because late reservations are released again ([ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md)). Settings: `Fulfillment:ReservationTimeout`, `Fulfillment:TimeoutBatchSize`, `Fulfillment:CheckInterval` ([FulfillmentOptions](../../src/Ordering.Application/Fulfillment/FulfillmentOptions.cs)); tests move a fake clock instead of waiting ([`Timeout_cancels_the_order_when_no_reply_arrives_within_the_configured_period`](../../tests/Integration.Tests/FulfillmentFlowTests.cs)).

## The state machine

```mermaid
stateDiagram-v2
    [*] --> AwaitingReservation: order submitted
    AwaitingReservation --> Completed: StockReserved (order confirmed)
    AwaitingReservation --> Failed: StockReservationFailed (order cancelled with reason)
    AwaitingReservation --> TimedOut: no reply in time (order cancelled)
    AwaitingReservation --> Cancelled: order cancelled by someone else
    Completed --> Completed: duplicate StockReserved (ignored)
    Failed --> Failed: late StockReserved (stock released)
    TimedOut --> TimedOut: late StockReserved (stock released)
    Cancelled --> Cancelled: late StockReserved (stock released)
    Completed --> [*]
    Failed --> [*]
    TimedOut --> [*]
    Cancelled --> [*]
```

Transition methods on the state return `bool` ("did I move?"), so a duplicate or late message is simply a no-op or a release, never an exception.

## Delivery guarantees

- **At least once.** The outbox may publish a row twice (crash between "sent" and "marked processed"); the bus retries a failed handler ([MessageBusOptions](../../src/Shared.Messaging/InMemoryMessageBus.cs)) up to a limit and then dead-letters.
- **No ordering.** `OrderCancelled` can overtake `OrderSubmitted`; `StockReserved` can arrive after cancellation. Each case has a defined, tested outcome (tests 6 and `OrderCancelled_delivered_before_OrderSubmitted_still_ends_with_nothing_reserved`).
- **Idempotent consumers** via the inbox: [inbox-idempotency.md](inbox-idempotency.md).

## Orchestration versus choreography

| | Orchestration (what we built) | Choreography |
|---|---|---|
| Who knows the whole flow | one class (`OrderFulfillmentProcess`) | nobody; it emerges from reactions |
| Adding a step | edit the process | add a subscriber somewhere, hope the order is right |
| Debugging | read one class and one state table | trace events across contexts |
| Coupling | Ordering knows it needs a reservation (a command-like event) | publishers don't know who listens |
| Risk | the coordinator becomes a god class | cyclic, invisible dependencies |

For a flow with a business meaning ("an order is confirmed only once stock is reserved") and a timeout, an explicit owner is easier to teach and to test. Choreography fits fan-out ("when X happened, N unrelated things react").

## What the tests prove

[FulfillmentFlowTests](../../tests/Integration.Tests/FulfillmentFlowTests.cs) run the whole flow with two in-memory SQLite connections (one per context) and **explicit steps** (publish Ordering outbox, deliver the bus, publish Inventory outbox, deliver the bus), so every intermediate state can be asserted. No test waits for time to pass.

## Common mistakes

- Thinking the HTTP `200` for submit means "confirmed". It means "accepted, being fulfilled".
- Putting the confirm/cancel *business rule* in the process; the aggregate must still refuse an illegal change.
- Compensating by deleting data. A compensation is a **new forward action** (cancel, release), and it is itself idempotent.
- A timeout that fires on a state you already completed: the state check makes it a no-op.
- Forgetting the late message: "reserved after we gave up" leaks stock forever.

## Exercise for the reader

Add a second participant, `Payment`, that must authorise before the order is confirmed. Draw the new state diagram first. Does the saga wait for both replies in parallel or in sequence, and what do you release if payment fails after stock was reserved?

## Related documents

[ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md) · [ADR-0014](../08-decision-records/adr-0014-all-or-nothing-stock-reservation.md) · [Inbox and idempotent consumers](inbox-idempotency.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
