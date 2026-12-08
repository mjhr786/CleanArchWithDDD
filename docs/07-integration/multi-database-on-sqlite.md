# One database per context, on SQLite

Each bounded context owns its data: Ordering has `OrderingDbContext` and `Persistence:DatabasePath`; Inventory has [`InventoryDbContext`](../../src/Inventory.Infrastructure/Persistence/InventoryDbContext.cs) and `Inventory:Persistence:DatabasePath` ([InventoryPersistenceOptions](../../src/Inventory.Infrastructure/InventoryPersistenceOptions.cs)).

## Why separate databases

- **No cross-context joins, no shared tables.** If Ordering could `JOIN` Inventory's stock table, the schema would become a contract nobody wrote down, and the contexts could never be deployed or changed apart. With separate files a cross-context query is impossible, so the only path is the one we designed: messages.
- **Each context chooses its own consistency.** Inventory uses an optimistic `Version` per stock row; Ordering has its own. Their transactions never meet.
- **Each outbox/inbox is local.** Atomic writes need a local transaction. A shared outbox table would silently make two contexts share a transaction scope.

In tests each context gets its **own open in-memory connection** ([FlowFactory](../../tests/Integration.Tests/Support/FlowFactory.cs)): two private databases, like production.

## What SQLite cannot demonstrate

| Topic | In production | Here |
|---|---|---|
| Real concurrency | many app instances, row locks, true parallel writers | one process; a shared in-memory connection serialises everything, so the race test **emulates** the loser by bumping the version between read and write ([`FaultInjectingReservedHandler` hooks](../../tests/Integration.Tests/Support/FlowFactory.cs)) |
| Network failures between app and DB | timeouts, partial failures | none |
| Row versions | `rowversion` / `xmin` maintained by the database | our manual `Version` column ([SqliteVersionTokens](../../src/Inventory.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs)) |
| Outbox polling by several instances | `SKIP LOCKED` / leases | one single processor |
| Different servers per context | per-service database, credentials, backup | two files |
| Cross-DB atomicity | impossible, hence outbox/inbox | impossible too (and not attempted) |

## Provider isolation per context

Each context keeps its SQLite-only code in its own namespace, marked `// PROVIDER-SPECIFIC (SQLite)`: `Ordering.Infrastructure.Persistence.SqliteSpecific` and `Inventory.Infrastructure.Persistence.SqliteSpecific`. [ModularMonolithTests](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs) checks the namespace and the marker for Inventory just like [ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) does for Ordering. Switching Inventory to PostgreSQL would touch only that namespace and `DependencyInjection`.

## Configuration

```json
"Inventory": {
  "Persistence": { "DatabasePath": "data/inventory.db", "ApplyOnStartup": false, "SeedDemoData": false },
  "Outbox": { "PollingInterval": "00:00:02", "BatchSize": 20, "MaxRetries": 5, "RunProcessor": true },
  "ConcurrencyRetry": { "MaxAttempts": 3 }
}
```

Development turns on `ApplyOnStartup` (`EnsureCreated`, no migrations committed: see [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md)) and `SeedDemoData` (TSHIRT-BLUE-M 50, MUG-WHITE 5, BOOK-EUR 1, the last one for the "last unit" scenario).

## What changes in production

- Each context gets its own server or at least its own schema and credentials; the app user of one cannot read the other.
- Real migrations per context, run by a pipeline step, not on startup.
- The outbox processor takes a lease or `SKIP LOCKED` so several instances can run.
- Backups, restore points and retention are per context, which is a feature: Inventory can be restored without rolling back orders (and the saga then has to cope with the difference).

## Common mistakes

- Pointing both contexts at the same file "to keep it simple": the first cross-context query is then one line away.
- Sharing one `DbContext` for both: it defeats the whole boundary.
- Believing the green race test proves production concurrency. It proves the *logic* (conflict → retry → one winner), not the database's locking.
- Putting the connection string of one context into the other's options.

## Exercise for the reader

Make Inventory's database path a different configured file and run the Api with `ApplyOnStartup`. Open both files with any SQLite viewer: which tables does each contain, and where is the proof that an order's stock reservation is not in the Ordering file?

## Related documents

[ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
