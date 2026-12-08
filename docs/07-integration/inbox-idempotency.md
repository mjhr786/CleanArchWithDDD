# Inbox and idempotent consumers

The bus delivers **at least once** and in **no particular order**, so every consumer must be able to receive the same message twice, or in the wrong order, and still end in the right state. The tool is the **inbox**.

Decision: [ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md).

## The table

Each context has its own `InboxMessages` table in its own database: [Ordering](../../src/Ordering.Infrastructure/Persistence/Inbox/InboxMessage.cs) and [Inventory](../../src/Inventory.Infrastructure/Persistence/Inbox/InboxMessage.cs).

| Column | Meaning |
|---|---|
| `MessageId` (**primary key**) | the integration event's `EventId` |
| `Type` | the message type name (for diagnostics) |
| `ProcessedOn` | time from `IClock` |

## The flow

[`InboxIntegrationEventHandler`](../../src/Ordering.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs) (a decorator, one per context) wraps every integration-event handler:

1. `HasProcessedAsync(messageId)`: if yes, return. **Duplicate = no-op.**
2. Run the real handler (which dispatches a command: its changes are staged by the unit of work).
3. `Record(messageId, type, now)` stages an inbox row.
4. The command's commit saves **the handler's changes and the inbox row in one `SaveChanges`/transaction** ([`EfUnitOfWork`](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs) attaches the pending inbox row right before saving).

The same-transaction rule is the point. If the row were saved separately:

| Order | Crash in between | Result |
|---|---|---|
| change first, row second | after the change | redelivery repeats the change (double reservation) |
| row first, change second | after the row | redelivery is skipped, the change never happened (lost message) |
| both in one transaction | anywhere | all or nothing, redelivery is correct |

## The race: two consumers, one message

`HasProcessedAsync` is a *read*. Two deliveries of the same message processed at the same moment can both read "not processed", both do the work, and both try to insert the row. The **primary key** (a unique constraint on `MessageId`) lets exactly one insert succeed. The other transaction fails as a whole, **including its business changes**. The unit of work reports `ApplicationErrors.DuplicateMessage`; [`EnsureHandled`](../../src/Ordering.Application/Messaging/ResultExtensions.cs) treats that as "somebody else did it" and returns normally. Proven by [`Two_consumers_racing_on_the_same_message_are_stopped_by_the_inbox_primary_key`](../../tests/Integration.Tests/InboxAndDeliveryTests.cs).

Without the unique constraint the read-then-write check alone would be a race, and a test could not catch it deterministically.

## Two layers of defence

The inbox is not the only guard:

- **Message-level:** same `EventId` twice → skipped.
- **Business-level:** a *new* message for the same order is still harmless. Inventory keeps one reservation per order (INV-INV-07); Ordering's process state refuses to move twice ([`A_second_OrderSubmitted_with_a_NEW_message_id_for_the_same_order_still_reserves_once`](../../tests/Integration.Tests/InboxAndDeliveryTests.cs)). An outbox may re-publish with a new id after a rebuild, so do not rely on message ids alone.

## Out-of-order and late messages

| Arrival | Behaviour |
|---|---|
| `StockReserved` twice | second skipped by the inbox |
| `StockReserved` after the order was cancelled | process publishes a new `OrderCancelled` → Inventory releases ([test](../../tests/Integration.Tests/FulfillmentFlowTests.cs)) |
| `OrderCancelled` before `OrderSubmitted` | release finds nothing (no-op, success); the late `OrderSubmitted` then reserves, Ordering sees its order cancelled and answers with a release. Converges. No tombstone is stored (a shortcut) |
| handler throws (crash) | nothing persisted, the bus redelivers, the second attempt succeeds ([`A_crash_after_reserving_but_before_the_commit_...`](../../tests/Integration.Tests/InboxAndDeliveryTests.cs)) |
| handler keeps throwing | after `MaxDeliveryAttempts` the bus moves it to the dead-letter list, nothing changed |

Failed handling *throws* (so the transport retries) except for `DuplicateMessage`, which is success.

## Common mistakes

- Checking the inbox, doing the work, and recording the row in a **second** transaction.
- No unique constraint ("we check first, so it is fine").
- Deduplicating by a field that is not unique per message (order id): two different messages about one order would be dropped.
- Keeping the inbox forever. Production needs a retention job (delete rows older than the longest possible redelivery window).
- Treating a business "no" as a failure to retry: a rejected reservation is a *stored answer*, not an exception.

## Exercise for the reader

Remove the unique constraint in [`InboxMessageConfiguration`](../../src/Inventory.Infrastructure/Persistence/Configurations/InboxMessageConfiguration.cs) mentally (or really). Which test would fail first, and what would the database contain afterwards?

## Related documents

[ADR-0016](../08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
