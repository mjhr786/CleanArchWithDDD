# Persistence ignorance and the EF Core mapping

> Question this answers: *can a rich domain model (private setters, value objects, strongly typed ids, a private list of lines) be stored by EF Core without bending the model, and what does it cost when we try?*
> Decisions behind it: [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md). Where each provider-specific piece lives: [sqlite-vs-production-database.md](sqlite-vs-production-database.md).

## Context

The Domain layer must not know a database exists ([clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md)). `Order` has no public setters, keeps its lines in a private `List<OrderLine>`, uses `readonly record struct` ids and value objects with private constructors and `Create` factories. EF Core was designed around mutable classes with public properties. Persistence ignorance is therefore a negotiation, and this doc lists **every concession** so nobody discovers them by accident.

## Decision

All mapping lives in Infrastructure, in one [`IEntityTypeConfiguration<T>`](../../src/Ordering.Infrastructure/Persistence/Configurations/) class per entity. The Domain has no EF attribute, no EF type and no public parameterless constructor.

| Domain construct | How it is stored | Where |
|---|---|---|
| `OrderId`, `OrderLineId`, `ProductId`, `CustomerId` (`record struct`) | one `Guid` column, via a value converter | [ValueConverters.cs](../../src/Ordering.Infrastructure/Persistence/Converters/ValueConverters.cs) |
| `Sku`, `Currency`, `Quantity`, `CancellationReason` (one scalar inside) | one column, converter reads through the `Create` factory | same file |
| `Money` (amount + currency) | **owned type**: two columns on the line, `UnitPriceAmount` / `UnitPriceCurrency` | [OrderLineConfiguration.cs](../../src/Ordering.Infrastructure/Persistence/Configurations/OrderLineConfiguration.cs) |
| `ShippingAddress` (six fields) | **owned type**: six columns on the order row | [OrderConfiguration.cs](../../src/Ordering.Infrastructure/Persistence/Configurations/OrderConfiguration.cs) |
| `Order.Lines` (read-only property over `_lines`) | one-to-many, **field access** to `_lines` | OrderConfiguration |
| `OrderStatus` enum | **string** column (`"Submitted"`) | OrderConfiguration |
| `decimal`, `DateTimeOffset` (anywhere) | integer cents / UTC ticks | provider-specific, [SqliteModelConventions.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteModelConventions.cs) |
| `Order.Total`, `Order.Currency`, `OrderLine.LineTotal`, `DomainEvents` | **not stored** (`Ignore`) | derived values have no second copy (INV-ORD-03, INV-ORD-11) |
| concurrency `Version`, `CreatedAt`, the line's `OrderId` foreign key | **shadow properties**: columns with no property on the class | [SqliteVersionTokens.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteVersionTokens.cs), [OrderingDbContext.cs](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs) |

Proof that it round-trips: [PersistenceRoundTripTests](../../tests/Ordering.Infrastructure.IntegrationTests/PersistenceRoundTripTests.cs) saves an order, reloads it in a **new DbContext** (so the result comes from the database, not EF's identity map) and compares every value object and id. A reloaded order still enforces its rules (`A_loaded_order_keeps_enforcing_its_rules_...`): EF rebuilt the real object, not a data bag.

### Status as a string, not an int

`Status` is stored as `"Draft"`, `"Submitted"`, ... A number would be smaller, but: `5` means nothing in a SQL console or a support query; inserting a new enum member in the middle (or reordering) silently changes the meaning of every stored row; and nothing stops an out-of-range number being written by a bug. The string costs a few bytes per row and one line of mapping (`HasConversion<string>()`), and a rename of an enum member becomes a deliberate data migration instead of an accident. The converter reads back only names the enum knows, so a typo in the table fails loudly.

## Why

The goal is not purity; it is that **the Domain's rules cannot be bypassed by persistence**. EF fills private state through reflection, but the objects are the real aggregates, so every later call still goes through the behaviour methods.

## The compromises, all of them

1. **Private constructors for EF.** `Order` already had a private parameterless constructor from the Domain phase. `OrderLine` gained one in this phase ([OrderLine.cs](../../src/Ordering.Domain/Orders/OrderLine.cs)) because EF cannot pass the `Money` owned type through a constructor parameter. Both are **private**, so no caller can create an invalid object, but the Domain source now contains a constructor that exists only for the database (documented in its comment). `Customer` needs none: EF binds its constructor parameters to properties by name.
2. **A non-generic `IAggregateRoot` interface** in [Domain/Abstractions](../../src/Ordering.Domain/Abstractions/IAggregateRoot.cs). `AggregateRoot<TId>` is generic, so code that must treat all roots alike (collect events, bump versions) had no single type to ask. It exposes the events and `ClearDomainEvents`, nothing that mutates state. EF is not mentioned.
3. **Reflection and field access.** EF writes `_lines` and the get-only properties through fields. A rename of `_lines` breaks the mapping at run time (a round-trip test catches it, the compiler cannot).
4. **Shadow properties** keep `Version`, `CreatedAt` and the foreign key off the Domain classes. Cost: they are reachable only through `EF.Property<T>(...)` or the change tracker, which is slightly obscure in queries ([OrderRepository.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs)).
5. **`ValueGeneratedNever()` on every key.** The domain creates its own Guid ids, and this setting says so. Be honest about what it buys: on EF Core 10, adding a line to a tracked order works with or without it (we removed it as an experiment and [`A_line_added_to_an_already_saved_order_is_inserted_not_updated`](../../tests/Ordering.Infrastructure.IntegrationTests/PersistenceRoundTripTests.cs) still passed). Where it matters is the paths that *infer* state from the key: `Update(graph)` and `Attach` treat a store-generated key that is already set as "this row exists" and issue an `UPDATE` for a brand-new row. We keep the setting so the id's owner is explicit and those paths cannot go wrong later; the test pins the behaviour we rely on.
6. **Converters re-validate on load.** Reading a `Sku` calls `Sku.Create(...).Value`, so a corrupt row throws instead of producing an invalid object. That is intended; the price is a throw during a query if someone edits the table by hand.
7. **Owned types** make `Money` and `ShippingAddress` columns of the owner. An optional owned type (the address, null until set) is "present" when its required columns are non-null; EF needs at least one required column to decide that.
8. **No lazy loading, no change-tracking proxies.** Both need public or virtual members. The repository therefore always loads the whole aggregate with an explicit `Include` ([`GetByIdAsync`](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs)). An aggregate is loaded and saved as a unit anyway; it is the consistency boundary.
9. **Specifications run in the database.** [`Specification<T>.ToExpression()`](../../src/Ordering.Domain/Abstractions/Specification.cs) is an expression tree in the Domain (BCL only); EF translates it to SQL in `ListAsync`. Only expressions EF can translate may appear in a specification; a method call it does not know fails at run time, not at compile time.
10. **Synchronous `SaveChanges` is disabled** ([`OrderingDbContext`](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs)): it would skip domain event dispatch and silently break the outbox guarantee.
11. **The whole aggregate is loaded for every command.** Fine for an order with a handful of lines; an aggregate with thousands of children would need a different boundary. Reads avoid the cost entirely ([OrderReadRepository](../../src/Ordering.Infrastructure/ReadModel/OrderReadRepository.cs), [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md)).

## Alternatives considered

- **A separate persistence model** (`OrderEntity` classes plus a mapper to the domain `Order`). The purest isolation: the Domain could be stored in anything. It doubles the classes and adds a mapping layer that must reproduce private state faithfully, which is where bugs hide. Worth it when the database shape must differ greatly from the model; not here.
- **Make the Domain EF-friendly** (public setters, attributes). Quick, and gives up the invariants the previous phase built. Rejected.
- **Complex properties instead of owned types** for `Money`. Newer EF feature with simpler semantics (no identity), but constructor binding for complex types is still limited; owned types were the mature choice. Revisit when it fits.
- **Dapper or raw SQL for the write side.** You would hand-write the private-state mapping. Not worth it; the read side shows where projections shine.

## Trade-offs

- The Domain is **persistence-ignorant, not persistence-free**: two private-constructor accommodations and one extra interface exist because of it. We chose to list them rather than hide them.
- EF's change tracker means a loaded aggregate is a tracked object: the DbContext's lifetime (one scope per request) is part of the design.
- Storing derived values would make reads faster and invite disagreement; we store none.

## What would change in production

- **Migrations** instead of `EnsureCreated` (see [sqlite-vs-production-database.md](sqlite-vs-production-database.md)).
- Indexes chosen from real query plans (we only index `Orders.CustomerId` and the outbox poll query).
- A mapping test that fails when a property of a Domain class is neither mapped nor `Ignore`d, so a new field cannot be forgotten.

## Common mistakes

- **Leaving a domain-assigned Guid key as "generated on add"**: harmless while you only `Add` and track, but `Update(detachedGraph)` then `UPDATE`s rows that do not exist yet.
- **Adding a public setter** "just so EF can fill it". EF does not need one: it uses the backing field.
- **Mapping `Total` as a column** "for convenience". Now there are two truths, and INV-ORD-11 is broken the first time they differ.
- **Storing an enum as an int** and later reordering the enum.
- **Loading half an aggregate** (a query that skips `Include(Lines)`) and calling domain methods on it: the invariants then run against incomplete data.
- **Letting EF types leak upwards**: returning `IQueryable` or an `EntityEntry` from a repository.

## Exercise for the reader

1. Add a `Notes` string to `Order` (Domain), with a behaviour method that sets it only on drafts. Map it **without** touching the Domain class beyond what the behaviour needs. Which file did you change in Infrastructure, and what would have happened to existing rows?
2. Rename `_lines` to `_orderLines` in the Domain only. How many tests fail, with what message, and at what moment (compile, model build, query)? Why can the compiler not warn you, and why is "everything fails at once" the *good* outcome here?
3. Remove `ValueGeneratedNever()` from `OrderLineConfiguration` and run the tests: nothing fails (we checked). Predict, then write the test that does fail: save a brand-new order by calling `dbContext.Update(order)` instead of `Add`. What exception do you get, and why does it say nothing about "keys"?

## Related documents

[SQLite here, a server database in production](sqlite-vs-production-database.md) · [ADR-0011](../08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md) · [Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
