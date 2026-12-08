# The transactional outbox

> Question this answers: *how do we save an order **and** tell Inventory about it, when a database and a message broker cannot share one transaction?*
> Decision records: [ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) (events are dispatched inside the save) and [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md). Contracts: [domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md).

## Context: the dual-write problem

Submitting an order must (1) change the database and (2) tell other contexts. Written naively:

```text
await db.SaveChangesAsync();      // step 1: order is Submitted
await broker.PublishAsync(evt);   // step 2: Inventory hears about it
```

These are two systems with **no shared transaction**, so every gap between them is a failure mode:

| Crash or error happens... | Result |
|---|---|
| after step 1, before step 2 | Order is `Submitted`, **nobody was told**. Stock is never reserved. Silent, permanent. (Hot spot H3/H5 in [event-storming.md](../01-strategic-design/event-storming.md).) |
| in step 2 (broker down), after step 1 | Same: saved but not published. |
| publish first, save second | Inventory reserves stock for an order that **never existed** (the save then fails). |
| retry both on any error | Duplicates: published twice or saved twice. |

You cannot fix this by being careful; the gap is structural. The previous phase wrote the weakness down ([ADR-0009](../08-decision-records/adr-0009-domain-events-dispatched-after-commit.md)); this phase removes it.

## Decision

Turn the **two writes into one** by making the "message" a row in the **same database**, and move delivery to a separate step that can be retried safely.

1. **Write side (same transaction).** `OrderSubmitted` is a domain event. During `SaveChangesAsync`, [`OrderingDbContext`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) dispatches it to [`OrderSubmittedEventHandler`](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs), which calls the port `IIntegrationEventPublisher`. The adapter, [`OutboxIntegrationEventPublisher`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs), only **adds an `OutboxMessages` row to the same DbContext**. The one `SaveChanges` then writes the order change and the outbox row together: both exist or neither does.
2. **Delivery side (separate, retried).** [`OutboxProcessor`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs), a `BackgroundService`, polls for unprocessed rows (oldest first), sends each to [`IIntegrationEventBus`](../../src/Shared.Messaging/IIntegrationEventBus.cs) and marks it processed. The bus is now the shared, asynchronous [in-memory bus](../../src/Shared.Messaging/InMemoryMessageBus.cs) (a `Channel<T>` with retries and a dead-letter list) that Inventory also uses; a real broker would replace it without touching either context. The consuming side has its own outbox mirror, the inbox: [inbox-idempotency.md](../07-integration/inbox-idempotency.md).
3. **At-least-once + idempotent consumers.** The processor delivers *then* marks processed, so a crash between the two re-delivers. Every consumer therefore ignores an `EventId` it has already handled (the in-memory bus shows the pattern).

The table ([`OutboxMessage`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxMessage.cs)): `Id` (= the event's `EventId`), `OccurredOn`, `Type` (a stable contract name such as `OrderSubmitted.v1` from [`OutboxTypeRegistry`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxTypeRegistry.cs), never a CLR name), `Payload` (JSON), `ProcessedOn`, `Error`, `RetryCount`.

### Happy path

```mermaid
sequenceDiagram
    participant API as Command pipeline
    participant DB as OrderingDbContext
    participant H as OrderSubmittedEventHandler
    participant OB as Outbox publisher (adapter)
    participant T as Database (one transaction)
    participant P as OutboxProcessor (background)
    participant B as Event bus / broker
    participant I as Inventory (consumer)
    API->>DB: CommitAsync() -> SaveChangesAsync()
    DB->>H: dispatch OrderSubmitted (BEFORE writing)
    H->>OB: PublishAsync(OrderSubmittedIntegrationEvent)
    OB->>DB: Add(OutboxMessage)  (no save)
    DB->>T: BEGIN; UPDATE Orders; INSERT OutboxMessages; COMMIT
    Note over T: both rows or neither
    API-->>API: command succeeded
    loop every PollingInterval
        P->>T: SELECT unprocessed ORDER BY OccurredOn LIMIT BatchSize
        P->>B: PublishAsync(event)
        B->>I: deliver
        P->>T: UPDATE OutboxMessages SET ProcessedOn = now
    end
```

### Crash between steps

```mermaid
sequenceDiagram
    participant DB as Database
    participant P as OutboxProcessor
    participant B as Bus / broker
    participant I as Consumer (idempotent)
    Note over DB: Command committed: Order=Submitted AND outbox row exist
    Note over P: Crash #1: process dies right after the commit
    P--xP: (restart)
    P->>DB: SELECT unprocessed  -> finds the row (nothing was lost)
    P->>B: PublishAsync(event)
    B->>I: deliver (EventId = E1)
    Note over P: Crash #2: dies BEFORE marking processed
    P--xP: (restart)
    P->>DB: SELECT unprocessed  -> same row again
    P->>B: PublishAsync(event)  (duplicate!)
    B->>I: deliver (EventId = E1 again)
    I->>I: already handled E1 -> ignore
    P->>DB: UPDATE ProcessedOn
```

Compare with the naive version: a crash between save and publish **loses** the event forever. With the outbox, the event is already durable the moment the order is, so the worst case is a *late* or *repeated* message, never a missing one.

## Why

- The only operation that can make "state change" and "intent to tell" atomic is **one local transaction**. The outbox row *is* the intent.
- Publishing then becomes an idempotent, retryable background concern, which is what brokers and networks need anyway.
- Dispatching inside the save is what lets the handler's row join the transaction ([ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)). The handler must therefore only do things that can be rolled back: write rows, never call a broker or an e-mail server.

## What the tests prove

[OutboxTests](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs), on SQLite in memory:

- **Atomicity, success:** a submitted order leaves exactly one `OrderSubmitted.v1` row, unprocessed.
- **Atomicity, failure (handler throws):** the order stays `Draft` and no row exists.
- **Atomicity, failure (database rejects a row mid-save):** the order insert is rolled back with it.
- **Idempotency:** running the processor twice delivers once; forcing a redelivery (clearing `ProcessedOn`, the "crash before marking" case) delivers twice but the consumer's effect happens **once**.
- **Poison message:** after `MaxRetries` failures a message keeps its `Error`, is skipped, and does not block the message behind it.
- **Settings** (section `Outbox` in [appsettings.json](../../src/Ordering.Api/appsettings.json)): `PollingInterval`, `BatchSize`, `MaxRetries`, and `RunProcessor` (`false` registers the poller but does not start it; the API integration tests use it and call `ProcessOnceAsync` themselves). `DegradedAfter` / `UnhealthyAfter` are the thresholds of the lag health check described in [observability.md](../06-presentation/observability.md).
- **Registry completeness:** every integration event class is registered, or publishing it would fail at run time.

Mutation check done while writing them: disabling the event dispatch in `SaveChangesAsync` fails six of these tests.

## Alternatives considered

- **Two-phase commit / distributed transaction.** Not supported by most brokers and cloud databases, slow, fragile.
- **Publish after commit and hope** (what [ADR-0009](../08-decision-records/adr-0009-domain-events-dispatched-after-commit.md) did). Simple, loses events.
- **Publish before commit.** Announces changes that then fail to save.
- **Change data capture** (read the database log and publish). The most robust at scale; needs provider tooling we cannot assume here.
- **Event sourcing.** The event log *is* the state; a different, much larger decision.
- **Provider notifications** (LISTEN/NOTIFY, SQL Server Service Broker) to avoid polling. Provider-specific, so excluded by [ADR-0001](../08-decision-records/adr-0001-sqlite-instead-of-postgres.md).

## Trade-offs

- **Latency:** delivery waits for the next poll (default 2 seconds), not milliseconds.
- **At-least-once, not exactly-once.** Duplicates are possible by design; consumers must deduplicate.
- **Ordering is per poll batch**, oldest first, but retries can reorder a failing message relative to later ones. Consumers must not assume strict order across aggregates (event-storming hot spot H1).
- **The table grows.** Nothing deletes processed rows yet.
- **One poller.** Single instance only (below).
- Polling the table is a (small) permanent load on the database.

## Several instances in production

Our processor is a **single-instance poller**: one process owns delivery, guarded in-process by a semaphore. Two instances would both `SELECT` the same unprocessed rows and both deliver them. Idempotent consumers make that *correct*, but it wastes work and multiplies broker traffic. For several instances you need **row claiming**, so each row is delivered by one instance at a time:

| Technique | How | Where it works |
|---|---|---|
| `SELECT ... FOR UPDATE SKIP LOCKED` | each poller locks a batch of rows inside a transaction; other pollers skip locked rows instead of waiting | PostgreSQL, MySQL 8, Oracle; SQL Server spells it `WITH (UPDLOCK, READPAST)`. **Not SQLite**, so we cannot use it and must not depend on it. |
| **Leases** | add `LockedBy` and `LockedUntil` columns; a poller claims rows with an atomic `UPDATE ... WHERE LockedUntil < now` and processes only what it claimed; an expired lease means the owner died, so another instance takes over | any database with atomic conditional updates (this works on SQLite too) |
| **Partitioning** | instance *n* handles rows whose `hash(AggregateId) % N = n` | any database; also preserves per-aggregate ordering |
| **Leader election** | only one instance polls at a time (a lock row or an orchestrator) | any |

Claiming does not remove duplicates (a lease can expire while the owner is merely slow), so **idempotent consumers stay mandatory**. The `Id = EventId` column and the consumer-side check are what make every option above safe.

## What would change in production

- A real broker adapter behind `IIntegrationEventBus`, with publisher confirms.
- Claiming (leases or `SKIP LOCKED`), a retention job that deletes or archives processed rows, and a dashboard/alert on poison messages and on the age of the oldest unprocessed row.
- Exponential back-off per message instead of retrying on the next poll, and a dead-letter store with a replay tool.
- A durable **inbox** table on the consumer side: now built, see [inbox-idempotency.md](../07-integration/inbox-idempotency.md) (it replaced the in-memory dedupe).
- Schema versions of integration events (`OrderSubmitted.v2`) and tracing ids in the payload.

## Common mistakes

- **Calling the broker from inside the domain-event handler.** It runs inside the transaction; if the save later fails the message is already out (the original dual-write bug, relocated).
- **Marking the row processed before delivering it.** A crash then loses the message; deliver first, mark second, accept duplicates.
- **A non-idempotent consumer.** At-least-once delivery will eventually double-charge somebody.
- **Writing the outbox row in a separate `SaveChanges`** (or a separate DbContext). It must share the transaction of the change it announces; that is the whole point.
- **Storing `Type.FullName`.** Renaming a class then orphans messages already in the table.
- **Retrying forever.** One bad message then blocks the queue; we cap retries and keep poison rows for inspection.
- **Assuming strict global ordering.**

## Exercise for the reader

1. Delete the line that adds the row in `OutboxIntegrationEventPublisher` and run [OutboxTests](../../tests/Ordering.Infrastructure.IntegrationTests/OutboxTests.cs). Which tests fail, and do any fail in the *Domain* or *Application* test projects? What does that say about where this guarantee lives?
2. Write a test for the crash between "delivered" and "marked processed" that does not clear `ProcessedOn` by hand: make the **bus** throw *after* recording the delivery for the first call only. What does `RetryCount` become, and is that fair to the message?
3. Add a `LockedUntil` column and make `ProcessOnceAsync` claim its batch with one conditional `UPDATE`. Run two processors against the same database in one test. What is the smallest number of duplicate deliveries you can prove, and why is it not zero?

## Related documents

[ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) · [ADR-0009](../08-decision-records/adr-0009-domain-events-dispatched-after-commit.md) · [Inbox and idempotent consumers](../07-integration/inbox-idempotency.md) · [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
