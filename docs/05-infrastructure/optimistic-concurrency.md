# Optimistic concurrency

> Question this answers: *two requests change the same order at the same moment; how does the second one find out instead of silently overwriting the first?*
> Decision record: [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md). Provider summary: [sqlite-vs-production-database.md](sqlite-vs-production-database.md).

## Context

A customer double-clicks "Submit" in two tabs; support cancels an order while the warehouse confirms it. Both requests load the order at version *n*, both change it, both save. Without a check, the last writer wins and the first change vanishes without any error: a **lost update**, which for an aggregate means an invariant (say INV-ORD-11, the total) can be broken without any code path being wrong.

Pessimistic locking (hold a row lock while a human thinks) does not fit web requests. **Optimistic concurrency** assumes conflicts are rare and *detects* them at save time: every row carries a version, and an `UPDATE` only succeeds if the version is still the one we read.

## Decision

A manual integer `Version` column on every aggregate root, configured as a concurrency token and **maintained by the application** because SQLite has no row-version feature. It is a **shadow property**, so the Domain classes do not carry it.

| Piece | File |
|---|---|
| Declare `Version` as a concurrency-token shadow column on every `IAggregateRoot` | [SqliteModelConventions.AddVersionTokens](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteModelConventions.cs) |
| Bump it before each save, for every changed aggregate | [SqliteVersionTokens.Bump](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs), called from [`OrderingDbContext.SaveChangesAsync`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) |
| Translate EF's exception into an Application result | [`EfUnitOfWork`](../../src/Ordering.Infrastructure/Persistence/Repositories/EfUnitOfWork.cs) returns `Result.Failure(`[`ApplicationErrors.ConcurrencyConflict`](../../src/Ordering.Application/Errors/ApplicationErrors.cs)`)` |

How it works: when a root is `Modified` (or `Deleted`), `Version` becomes `original + 1` and EF writes

```sql
UPDATE Orders SET Status = @p0, Version = @p1 WHERE Id = @p2 AND Version = @p3;  -- p3 = the version we read
```

If another writer already moved the row to *n + 1*, the `WHERE` matches **0 rows**, EF sees "expected 1, affected 0" and throws `DbUpdateConcurrencyException`. New roots start at version 1.

**The aggregate is the unit.** Changing only an *order line* also bumps the *order's* version. Otherwise "writer A changes a line quantity" and "writer B cancels the order" would not conflict, although both depend on the same aggregate state. [`A_change_to_a_LINE_conflicts_with_a_change_to_the_order_because_the_aggregate_is_the_boundary`](../../tests/Ordering.Infrastructure.IntegrationTests/ConcurrencyTests.cs) proves it.

### A conflict, step by step

```mermaid
sequenceDiagram
    participant A as Request A
    participant B as Request B
    participant DB as Database
    A->>DB: load Order (Version = 3)
    B->>DB: load Order (Version = 3)
    A->>A: order.Cancel(...)
    B->>B: order.Submit(...)
    A->>DB: UPDATE ... SET Version=4 WHERE Id=X AND Version=3
    DB-->>A: 1 row affected: success
    B->>DB: UPDATE ... SET Version=4 WHERE Id=X AND Version=3
    DB-->>B: 0 rows affected (row is at Version 4)
    B->>B: DbUpdateConcurrencyException (inside EfUnitOfWork)
    B-->>B: Result.Failure(ConcurrencyConflict)
    Note over B: pipeline returns the failure; nothing was written; B reloads and decides again
```

Tests: [ConcurrencyTests](../../tests/Ordering.Infrastructure.IntegrationTests/ConcurrencyTests.cs) use two scopes (two DbContexts). The second commit returns `ConcurrencyConflict`; **no EF exception escapes**, also not through the real command pipeline. Mutation check: removing the `Bump` call fails the three conflict tests.

### What a conflict means to a caller

It is an expected, recoverable business-level outcome, so it is a `Result` failure with a stable code (`ConcurrencyConflict`), not an exception ([ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)). The Api phase will map it to HTTP **409 Conflict**. The right reaction is *reload and retry the decision* (for an idempotent command, automatically once or twice; for a user's edit, show "this order changed, please review"). After a conflict `EfUnitOfWork` clears the change tracker so nothing reuses stale state.

## Why

- A version number in the row is portable: any database can compare an integer in a `WHERE`.
- Bumping in `SaveChangesAsync` means **no handler or aggregate can forget**; the Domain has no version code at all.
- A shadow property keeps persistence bookkeeping out of the model.

## Our `Version` vs `rowversion` vs `xmin`

| | Manual `Version` (ours, SQLite) | `rowversion` (SQL Server) | `xmin` (PostgreSQL) |
|---|---|---|---|
| Who maintains it | **The application** (`SqliteVersionTokens`) | The database engine, on every update | The database engine: the id of the last transaction that touched the row |
| Type | `int` we increment | 8-byte binary, opaque | `xid`, exposed as `uint` |
| Can a writer forget? | Only if it bypasses `SaveChangesAsync` (raw SQL, bulk `ExecuteUpdate`) | **No**: even raw SQL updates move it | **No** |
| Visible in the model | Shadow property, column we own | `IsRowVersion()` | `xmin` system column mapped as a concurrency token |
| Needs a separate column | Yes | Yes | **No**, it exists on every row |
| Dependency on provider | none (this is why it works on SQLite) | provider-specific | provider-specific |

With a database-maintained token you delete `SqliteVersionTokens` and add one line of mapping; the rest (the exception translation, the tests) stays.

## Alternatives considered

- **Timestamp as the token.** Two writes in the same tick compare equal, clocks drift. A counter is exact.
- **Compare all columns** (EF's "all original values" mode). Wide `WHERE`, and misses changes that restore the old value.
- **Pessimistic locks** (`SELECT ... FOR UPDATE`). Holds a connection and a lock across user think time; SQLite locks the *whole database* on write anyway.
- **Serializable transactions only.** Fewer lost updates, more aborted transactions, provider-dependent behaviour.
- **Version as a Domain property.** Simple, but puts a persistence concern in every aggregate and relies on each behaviour method to bump it.

## Trade-offs

- **Bypass risk:** `ExecuteUpdate`, `ExecuteDelete` or raw SQL skip the bump and defeat the check for that write. Rule: aggregates change through aggregates.
- The conflict is detected at **commit**, after the work was done. Cheap for us; expensive if a handler called something slow first.
- SQLite serializes individual *writes* (one writer at a time), but that does not prevent a lost update: two requests can each READ version 3 and then write one after the other, with no lock held in between. The race exists on SQLite too; a server database simply has far more concurrent requests to expose it.
- Retried conflicts need idempotent commands.

## What would change in production

- Switch to `xmin` (PostgreSQL) or `rowversion` (SQL Server) and delete the manual bump.
- A bounded automatic retry for commands that are safe to repeat, with a metric for conflict rate (a high rate signals a hot aggregate).
- Return the current state (or its version) in the 409 response so a client can merge.

## Common mistakes

- **Bumping only when a root's own columns changed**, so a line-only change leaves the version alone and a real conflict is missed.
- **Reading the version *after* modifying** instead of using the original value: the `WHERE` then never matches.
- **Using `ExecuteUpdateAsync` on aggregates** "for speed" and bypassing the token.
- **Swallowing `DbUpdateConcurrencyException` and retrying blindly** with the *same* loaded state: the second attempt fails identically.
- **Letting the exception reach the API**, turning an expected conflict into a 500.
- **Treating the token as a business version number** shown to users; it is a technical detail.

## Exercise for the reader

1. Remove the loop in `SqliteVersionTokens.Bump` that handles changed children. Which single test fails, and what real-world bug does it represent?
2. Implement "retry once on `ConcurrencyConflict`" as a **decorator** (see [use-cases-and-handlers.md](../04-application-layer/use-cases-and-handlers.md)). Where in the pipeline order must it go, and why must it re-run the handler rather than just call `CommitAsync` again?
3. Sketch the PostgreSQL mapping with `xmin`. Which of the three files in the table above would you delete, and which test would you keep unchanged?

## Related documents

[ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md) · [SQLite here, a server database in production](sqlite-vs-production-database.md) · [ADR-0005](../08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) · [Use cases and handlers](../04-application-layer/use-cases-and-handlers.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
