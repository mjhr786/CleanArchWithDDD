# ADR-0011: Transactional outbox, application-managed version token and SQLite storage conversions

**Status:** Accepted

Related: [outbox-pattern.md](../05-infrastructure/outbox-pattern.md), [optimistic-concurrency.md](../05-infrastructure/optimistic-concurrency.md), [persistence-ignorance-and-ef-mapping.md](../05-infrastructure/persistence-ignorance-and-ef-mapping.md), [sqlite-vs-production-database.md](../05-infrastructure/sqlite-vs-production-database.md), [SqliteSpecific/](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/), [Outbox/](../../src/Ordering.Infrastructure/Persistence/Outbox/).

## Context

Infrastructure must store a rich aggregate in SQLite (ADR-0001) without teaching the Domain or Application anything about it, publish integration events reliably (ADR-0009's open problem, solved with ADR-0010), and stay swappable. SQLite lacks decimals, date types and a row-version feature, and `dotnet ef` is not available as a local tool.

## Decision

1. **Transactional outbox.** The `IIntegrationEventPublisher` adapter writes a row to `OutboxMessages` in the aggregate's transaction. A single-instance `BackgroundService` ([`OutboxProcessor`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxProcessor.cs)) polls for unprocessed rows, delivers them to an `IIntegrationEventBus` (in-memory for now), then marks them processed. Delivery is at-least-once; consumers deduplicate by `EventId`. Failed messages retry up to a configured count, then stay as poison rows. Polling interval, batch size and retry count are configuration (`Outbox:*`). No provider features (no `SKIP LOCKED`, no notifications). Row `Type` is a stable contract name from [`OutboxTypeRegistry`](../../src/Ordering.Infrastructure/Persistence/Outbox/OutboxTypeRegistry.cs), payload is JSON.
2. **Manual optimistic concurrency.** An integer `Version` **shadow** property on every aggregate root, configured as a concurrency token and bumped in `SaveChangesAsync` for each changed root, **including when only a child changed**. `DbUpdateConcurrencyException` becomes `ApplicationErrors.ConcurrencyConflict` in [`EfUnitOfWork`](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs); `IUnitOfWork.CommitAsync` returns a `Result`.
3. **SQLite storage conversions, applied by model convention** (so nothing can forget them): `decimal` ↔ integer cents (scale 2, throws on more places), `DateTimeOffset` ↔ UTC ticks. `OrderStatus` and loyalty tier are stored as **strings**; strongly typed ids as Guids; value objects through converters that re-validate on load; `Money`/`ShippingAddress` as owned types.
4. **Everything provider-specific sits in `Persistence.SqliteSpecific`**, each type marked `// PROVIDER-SPECIFIC (SQLite)`, enforced by architecture tests ([`ProviderIsolationTests`](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs)).
5. **No migration is committed.** There is no `.config/dotnet-tools.json`, and installing `dotnet-ef` (even locally) adds a tool not on the allowed list, so the owner chose the documented fallback: `EnsureCreated`, opt-in (`Persistence:ApplyOnStartup`) and Development only. `Microsoft.EntityFrameworkCore.Design` is therefore **not** added.
6. **New package:** `Microsoft.Extensions.Hosting.Abstractions` (for `BackgroundService`). Configuration is read by hand, so no binder package. `Microsoft.Extensions.Http` was not needed (the Catalog client is an in-memory fake behind an interface).
7. **Read side** is separate (`ReadModel/`), no-tracking projections into DTOs, stable sort by `CreatedAt` (a shadow column stamped on first save) then id, totals summed in memory.

## Why

- **Outbox:** the only portable way to make "state changed" and "tell others" atomic without distributed transactions.
- **Manual version:** SQLite has no engine-maintained token, and bumping inside `SaveChangesAsync` means no behaviour method can forget; shadow keeps the model clean.
- **Integer cents and UTC ticks:** exact, sortable, summable on an engine with no decimal or date types; applied by convention so the rule is global.
- **String enums:** survive reordering, readable in SQL.
- **Marked provider code:** moving to PostgreSQL becomes "replace one namespace".

## Alternatives considered

- **Outbox via change data capture or `LISTEN/NOTIFY`:** provider-specific.
- **Polling with `SKIP LOCKED` or leases now:** needed only with several instances; the leases approach is described, not built.
- **Separate persistence entities + mapper:** purest, doubles classes (see the mapping doc).
- **Domain `Version` property:** puts persistence in the model.
- **Store decimals as TEXT/double, dates as TEXT:** wrong sorting or lost cents.
- **Create the migration with a locally restored `dotnet-ef`:** needs permission for a tool outside the allowed list; declined.
- **`DbContext` interceptors for dispatch/versioning:** equivalent; the override reads top to bottom.

## Trade-offs

- At-least-once delivery, up to one poll interval of latency, a table that grows until a cleanup job exists.
- A bumped version only protects writes that go through `SaveChangesAsync`.
- Money is fixed to two decimals (matches `Money`; not suitable for currencies with other minor units).
- Instants only: offsets are discarded.
- No migration history; changing the model requires resetting the development database.
- The outbox type registry is maintained by hand (a test fails if an event is missing).

## What would change in production

PostgreSQL or SQL Server with native decimal and timestamp types (delete the conversions), `xmin`/`rowversion` (delete the bump), reviewed migrations applied by the pipeline, a real broker adapter, claiming (leases or `SKIP LOCKED`) for several poller instances, an outbox retention job, durable consumer inboxes, alerts on poison messages and on the age of the oldest unprocessed row.

## Common mistakes

- Writing the outbox row in a different transaction than the aggregate.
- Delivering outside the processor (calling a broker from a handler).
- Treating a passing SQLite suite as proof for PostgreSQL.
- Adding SQLite-only code outside `SqliteSpecific`.
- Mixing `EnsureCreated` with migrations on one database.

## Exercise for the reader

1. Add `OrderShippedIntegrationEvent`. List every file you must touch for it to reach the outbox, and which existing test fails if you forget one.
2. Change `MaxRetries` to 1 in a test host and replay the poison-message test. Which assertion needs to change, and why?
3. Write the paragraph that would go into a pull request proposing PostgreSQL: which classes are deleted, which added, and which tests become *more* meaningful?

## Related documents

[The transactional outbox](../05-infrastructure/outbox-pattern.md) · [Optimistic concurrency](../05-infrastructure/optimistic-concurrency.md) · [Persistence ignorance and the EF Core mapping](../05-infrastructure/persistence-ignorance-and-ef-mapping.md) · [SQLite here, a server database in production](../05-infrastructure/sqlite-vs-production-database.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
