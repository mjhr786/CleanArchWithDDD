# ADR-0001: SQLite instead of PostgreSQL

**Status:** Accepted

> Code links: the provider-specific namespace now exists, see [SqliteProviderSetup.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs) and [ADR-0002](adr-0002-clean-architecture-solution-layout.md). The in-memory test setup is [OrderingApiFactory.cs](../../tests/Ordering.Api.IntegrationTests/OrderingApiFactory.cs). The decimal converter and concurrency token do not exist yet; they will be linked when the Ordering mappings are written.

## Context

The original plan was PostgreSQL via `docker-compose`, with Testcontainers for integration tests.

The development machine has **no Docker and nothing can be installed**. The only things available are the .NET SDK and NuGet packages (see [CLAUDE.md](../../CLAUDE.md)). We still want a **real relational database** so the persistence lessons (transactions, constraints, concurrency, SQL translation) are honest.

## Decision

- Use **SQLite** through `Microsoft.EntityFrameworkCore.Sqlite` (NuGet only).
- Integration tests use **SQLite in-memory with a single shared open connection**. An in-memory SQLite database exists only while its connection is open, so the test fixture opens the connection, keeps it open for the test's lifetime, and hands the same connection to every `DbContext` (and to `WebApplicationFactory` where relevant).
- Keep the provider **swappable**: Domain and Application have zero knowledge of SQLite. Provider-specific code (value converters, concurrency-token handling) lives only in Infrastructure, in clearly marked classes (the namespace `Ordering.Infrastructure.Persistence.SqliteSpecific`, fixed in [ADR-0002](adr-0002-clean-architecture-solution-layout.md)). [ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) enforce the boundary.

## Why

- **Zero install.** It restores from NuGet and runs in-process.
- **A real relational engine.** Foreign keys, unique constraints, transactions and real SQL generation are exercised, unlike a fake provider.
- **Fast, isolated tests.** Each test gets its own in-memory database.
- **Teaches the right boundary.** Because SQLite lacks some features, we are forced to put the workarounds in one visible place in Infrastructure, which is the Clean Architecture lesson anyway.

## Alternatives considered

| Alternative | Why it lost |
|---|---|
| **SQL Server LocalDB** | Windows-only, needs SQL Server Express/LocalDB installed and a running service. Not guaranteed present and not installable here. |
| **EF Core InMemory provider** | Not relational: no constraints, no foreign keys, no real transactions, different query semantics. Tests can pass while production fails. Microsoft discourages it for testing. |
| **Installed PostgreSQL** | Needs an install, a service and credentials. Violates the "no installs" constraint. |

## Trade-offs

- **No native `decimal`.** SQLite stores numbers as `INTEGER`/`REAL`/`TEXT`. Money needs a value converter, and server-side comparison/aggregation of converted decimals has caveats.
- **No `rowversion` / `xmin`.** There is no database-generated concurrency token, so optimistic concurrency needs an application-managed token.
- **Limited `ALTER TABLE`.** Schema evolution (and therefore real migrations) is awkward; early phases create the schema directly.
- **Single-writer locking.** Concurrency behavior differs from a server database, so concurrency tests prove our logic, not production throughput.
- **Loose typing.** SQLite will accept values a stricter engine rejects, so bad data can slip through.
- **`DateTimeOffset` handling** needs care (stored as text, limited server-side translation).
- **No `SKIP LOCKED`**, so multi-worker outbox polling can't be demonstrated realistically.

## What would change in production

- **Concurrency token:** use PostgreSQL `xmin` (or SQL Server `rowversion`) as the database-generated concurrency token, and delete the app-managed token and its SQLite-specific handling.
- **Money:** map to native `numeric(18,2)` (or `decimal(18,2)`) and remove the decimal value converter.
- **Migrations:** real EF Core migrations, reviewed and applied as idempotent SQL scripts or migration bundles in the deployment pipeline, instead of creating the schema at startup.
- **Connection pooling:** a pooled data source (for example `NpgsqlDataSource`, optionally PgBouncer), with sensible timeouts and `EnableRetryOnFailure` for transient faults.
- **Outbox polling:** `SELECT ... FOR UPDATE SKIP LOCKED` so multiple workers can claim outbox messages without blocking or double-processing.

## Common mistakes

- Switching to the EF InMemory provider "because it's easier". It hides constraint and transaction bugs.
- Creating a **new connection per `DbContext`** with `Data Source=:memory:`. Each connection gets its own empty database, so tables "vanish". Share one open connection.
- Closing the shared connection early (for example, disposing it in a `using` before the test ends), which destroys the database.
- **Leaking provider types** (`Microsoft.Data.Sqlite`, SQLite-specific SQL or converters) into Domain or Application.
- Relying on SQLite's loose typing, so bugs only appear after moving to a strict database.
- Assuming SQLite concurrency behavior equals production behavior.

## Related documents

[ADR-0002](adr-0002-clean-architecture-solution-layout.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
