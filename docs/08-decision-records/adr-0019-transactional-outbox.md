# ADR-0019: Transactional outbox for integration events

**Status:** Accepted · **Date:** 2026-12-08. Umbrella record: [ADR-0011](adr-0011-outbox-version-token-and-sqlite-storage.md) (written together with the SQLite choices); this record isolates the outbox decision for readers who want only that.

**Code this governs:** [OutboxIntegrationEventPublisher.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxIntegrationEventPublisher.cs), [OutboxMessage.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxMessage.cs), [OutboxProcessor.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs), [OutboxTypeRegistry.cs](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxTypeRegistry.cs), the Inventory copy in [Inventory.Infrastructure/Persistence/Outbox](../../src/Inventory.Infrastructure/Persistence/Outbox/OutboxProcessor.cs), [IIntegrationEventPublisher.cs](../../src/Ordering.Application/Abstractions/IIntegrationEventPublisher.cs). Teaching text: [outbox-pattern.md](../05-infrastructure/outbox-pattern.md).

## Context

Saving an order and telling another context about it are two writes to two systems. Whichever order we do them in, a crash between them leaves the world inconsistent: a saved order nobody hears about, or a message about an order that was never saved (the *dual-write problem*).

## Decision

The "publish" port ([`IIntegrationEventPublisher`](../../src/Ordering.Application/Abstractions/IIntegrationEventPublisher.cs)) is implemented by **writing a row to an `OutboxMessages` table in the same database transaction** as the aggregate change. A separate background processor reads unprocessed rows oldest-first, sends them over the bus and marks them processed. Delivery is therefore **at least once**; consumers deduplicate with an inbox ([ADR-0022](adr-0022-inbox-for-idempotent-consumers.md)). Payloads use stable type names (`OrderSubmitted.v1`), so renaming a class cannot orphan stored rows. Each context has its own outbox in its own database.

## Why

- Atomic: the message exists if and only if the change was committed.
- The handler never touches a broker, so it can be rolled back with the transaction ([ADR-0010](adr-0010-domain-events-dispatched-before-commit.md)).
- It needs nothing but the database we already have.

## Alternatives considered

- **Publish after commit, in-process.** Simple, loses the event on a crash (this was our first version, [ADR-0009](adr-0009-domain-events-dispatched-after-commit.md)).
- **Publish before commit.** Announces changes that may roll back.
- **Distributed transaction (2PC).** Not available across independent stores, and brittle.
- **Change-data-capture on the business tables.** Excellent in production; needs infrastructure we may not install.
- **Event sourcing.** The events *are* the state; a much larger commitment ([retrospective](../13-retrospective.md)).

## Consequences

- Latency: a polling interval between commit and delivery.
- A table that grows: production needs cleanup/archiving (not built).
- Single-instance polling here; several instances need claiming ([exercise 9](../11-exercises.md)).
- Duplicates are possible by design, so every consumer must be idempotent.

## Common mistakes

- Calling `SaveChanges` inside the publisher: it must only *add* the row to the open unit of work.
- Marking a row processed before the bus accepted it.
- Using a class's assembly-qualified name as the stored type.

## What would change in production

A real broker with publisher confirms, several processors with `SKIP LOCKED` or leases, backoff and a dead-letter store with a replay tool, and retention.

## Related documents

[ADR-0011](adr-0011-outbox-version-token-and-sqlite-storage.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [ADR-0022](adr-0022-inbox-for-idempotent-consumers.md) · [ADR-0010](adr-0010-domain-events-dispatched-before-commit.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
