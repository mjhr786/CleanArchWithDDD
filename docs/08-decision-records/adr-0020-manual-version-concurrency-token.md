# ADR-0020: A manual `Version` concurrency token, hidden in Infrastructure

**Status:** Accepted · **Date:** 2026-12-08. Umbrella record: [ADR-0011](adr-0011-outbox-version-token-and-sqlite-storage.md).

**Code this governs:** [SqliteVersionTokens.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs), [SqliteModelConventions.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteModelConventions.cs), the Inventory copies in [Inventory.Infrastructure/Persistence/SqliteSpecific](../../src/Inventory.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs), [EfUnitOfWork.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs), [ConcurrencyRetryCommandDecorator.cs](../../src/Inventory.Application/Messaging/Decorators/ConcurrencyRetryCommandDecorator.cs). Teaching text: [optimistic-concurrency.md](../05-infrastructure/optimistic-concurrency.md).

## Context

Two users change the same order, or two reservations race for the last unit. Without protection the second save silently overwrites the first (lost update). We need *optimistic* concurrency: no locks, detect the conflict at save. SQL Server (`rowversion`) and PostgreSQL (`xmin`) keep a row version for us; SQLite does not.

## Decision

- Every aggregate root gets an integer `Version` **shadow property** (the Domain has no such field). Before each save, `SqliteVersionTokens` increments it for every changed root, **including roots whose only change is a child entity** (a new order line).
- EF configures it as a concurrency token, so the UPDATE becomes `... WHERE Id = @id AND Version = @old`; zero rows matched raises `DbUpdateConcurrencyException`.
- The unit of work converts that exception to a **`Result` failure** (`ApplicationErrors.ConcurrencyConflict`). The Api maps it to 409; Inventory's retry decorator ([ADR-0014](adr-0014-all-or-nothing-stock-reservation.md)) re-runs the command a configured number of times, then fails with a clear error.
- All of it lives in `SqliteSpecific`, marked `// PROVIDER-SPECIFIC (SQLite)`.

## Why

- Correctness without long locks; conflicts are rare and cheap to retry.
- The Domain stays ignorant of persistence: no `Version` property, no EF attributes.
- Keeping SQLite-only code in one namespace makes the production swap a deletion.

## Alternatives considered

- **Pessimistic locking.** SQLite locks the whole file; useless as a teaching device, bad for throughput anyway.
- **A `Version` property on the aggregate.** Simpler to see, but puts persistence in the Domain.
- **Last write wins.** Correct only when nobody cares about lost updates.
- **Timestamp as the token.** Clock resolution makes two writes in the same tick indistinguishable.

## Consequences

- We maintain code the database engines give away for free.
- A race test is only *emulated* on SQLite (one shared connection); see [multi-database-on-sqlite.md](../07-integration/multi-database-on-sqlite.md).
- Callers must be ready for a conflict result; for commands that cannot ask the user to retry, use the retry decorator.

## Common mistakes

- Forgetting to bump the root when only a child changed.
- Catching `DbUpdateConcurrencyException` in the Application layer. It must never see EF.
- Retrying on business failures. Only the conflict is retried.

## What would change in production

Map `xmin` (PostgreSQL) or `rowversion` (SQL Server) as the token and delete the bump code ([exercise 8](../11-exercises.md)).

## Related documents

[ADR-0011](adr-0011-outbox-version-token-and-sqlite-storage.md) · [Optimistic concurrency](../05-infrastructure/optimistic-concurrency.md) · [ADR-0014](adr-0014-all-or-nothing-stock-reservation.md) · [One database per context, on SQLite](../07-integration/multi-database-on-sqlite.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
