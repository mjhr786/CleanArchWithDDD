# ADR-0022: An inbox table for idempotent consumers

**Status:** Accepted · **Date:** 2026-12-08. Written together with [ADR-0016](adr-0016-orchestrated-saga-inbox-and-timeout.md); this record isolates the inbox.

**Code this governs:** [InboxIntegrationEventHandler.cs](../../src/Ordering.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs), [IInbox.cs](../../src/Ordering.Application/Abstractions/IInbox.cs), [EfInbox.cs](../../src/Ordering.Infrastructure/Persistence/Inbox/EfInbox.cs), [InboxMessage.cs](../../src/Ordering.Infrastructure/Persistence/Inbox/InboxMessage.cs), [EfUnitOfWork.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs), the Inventory copies ([EfInbox.cs](../../src/Inventory.Infrastructure/Persistence/Inbox/EfInbox.cs), [InboxIntegrationEventHandler.cs](../../src/Inventory.Application/Messaging/Decorators/InboxIntegrationEventHandler.cs)). Teaching text: [inbox-idempotency.md](../07-integration/inbox-idempotency.md).

## Context

The outbox ([ADR-0019](adr-0019-transactional-outbox.md)) and the bus deliver *at least once*, and a failed handler is redelivered. A consumer that reserved stock on the first delivery must not reserve it again on the second.

## Decision

Each context has an `InboxMessages` table in its own database (`MessageId` as **primary key**, `Type`, `ProcessedOn`). A decorator around every integration-event handler skips a message whose id is already recorded and otherwise stages an inbox row that is saved **in the same transaction** as the handler's changes. If two deliveries race, the primary key lets one commit; the other's whole transaction fails and is treated as "already handled". Business-level idempotency (one reservation per order, a saga state that cannot move twice) backs it up.

## Why

- Same transaction means "handled" and "recorded" cannot disagree after a crash.
- A unique constraint is the only race-proof dedupe; a read-then-write check is not.
- The business-level guards cover re-published messages that carry a new id.

## Alternatives considered

- **In-memory dedupe set.** Forgets on restart; our first version.
- **Idempotent handlers only (no table).** Possible for naturally idempotent operations, but not provable for all and not generic.
- **Exactly-once delivery from the broker.** Not generally available; usually "effectively once" built from this very pattern.
- **Recording the id in a separate transaction.** Loses or duplicates messages on a crash.

## Consequences

- One insert per message and a table that needs a retention job (not built).
- Handlers must throw on genuine failure so the transport retries; only `DuplicateMessage` counts as success.
- Slightly more infrastructure per context, duplicated on purpose ([ADR-0015](adr-0015-one-shared-contracts-project.md)).

## Common mistakes

- Dedupe by a business key instead of the message id.
- No unique constraint.
- Treating a rejected-but-valid business answer as a failure to retry.

## What would change in production

Retention of rows older than the longest possible redelivery; often a broker feature (deduplication window) complements it.

## Related documents

[ADR-0016](adr-0016-orchestrated-saga-inbox-and-timeout.md) · [Inbox and idempotent consumers](../07-integration/inbox-idempotency.md) · [ADR-0019](adr-0019-transactional-outbox.md) · [ADR-0015](adr-0015-one-shared-contracts-project.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
