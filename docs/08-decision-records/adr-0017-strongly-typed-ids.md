# ADR-0017: Strongly typed identifiers

**Status:** Accepted · **Date:** 2026-12-08

**Code this governs:** [OrderId.cs](../../src/Ordering.Domain/Orders/OrderId.cs), [OrderLineId.cs](../../src/Ordering.Domain/Orders/OrderLineId.cs), [ProductId.cs](../../src/Ordering.Domain/Orders/ProductId.cs), [CustomerId.cs](../../src/Ordering.Domain/Customers/CustomerId.cs), [ReservationId.cs](../../src/Inventory.Domain/Reservations/ReservationId.cs), [ValueConverters.cs](../../src/Ordering.Infrastructure/Persistence/Converters/ValueConverters.cs). Teaching text: [entities-vs-value-objects.md](../03-domain-layer/entities-vs-value-objects.md).

## Context

Almost every method in this model takes two or three ids: an order, a customer, a product. With `Guid` everywhere, `Submit(customerId, orderId)` compiles when the arguments are swapped, and the bug shows up as "not found" at runtime, or worse as the wrong row.

## Decision

Each aggregate and each referenced concept gets its own id type: a small `readonly record struct` wrapping a `Guid` (`OrderId`, `OrderLineId`, `ProductId`, `CustomerId`, Inventory's `ReservationId`). Domain and Application signatures use them. Primitives (`Guid`) appear only at the edges: HTTP contracts, commands, and integration events. EF Core maps them with value converters that live in Infrastructure.

## Why

- The compiler rejects swapped ids; the type documents what a parameter *is*.
- A `ProductId` is a different thing from an `OrderId` even though both are 16 bytes: the model says so.
- A record struct costs nothing at runtime and gives value equality for free.

## Alternatives considered

- **Plain `Guid`/`int`.** Least code, no protection. Right for scripts and CRUD.
- **Class-based value objects for ids.** Extra allocation and null handling for no extra safety.
- **Source generators or a library for typed ids.** Less boilerplate, but a new dependency (not on the allowed list) and hidden code, against the "visible mechanics" goal.

## Consequences

- Boilerplate: one tiny file per id, one converter each. Counted in [when-not-to-use-ddd](../09-when-not-to-use-ddd.md).
- Conversions at every boundary (`new OrderId(command.OrderId)`). Deliberate: the edge is where untrusted primitives become trusted types.
- The Application layer's public contracts must stay primitive; an architecture rule checks it (`ContractTypesExposingDomainTypes`).

## Common mistakes

- Exposing the typed id in an HTTP contract or integration event: the wire format then depends on a domain type.
- Adding implicit conversions to and from `Guid`: it re-opens the swap bug.
- Using the `default` struct as a real id. `IsEmpty` exists to reject it.

## What would change in production

Nothing structural. At scale you would consider sequential (time-ordered) GUIDs for index locality.

## Related documents

[Entities vs value objects](../03-domain-layer/entities-vs-value-objects.md) · [When not to use DDD and Clean Architecture](../09-when-not-to-use-ddd.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
