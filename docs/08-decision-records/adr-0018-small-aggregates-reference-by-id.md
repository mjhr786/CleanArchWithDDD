# ADR-0018: Small aggregates that reference each other by id

**Status:** Accepted · **Date:** 2026-12-08

**Code this governs:** [Order.cs](../../src/Ordering.Domain/Orders/Order.cs) (holds a `CustomerId` and `ProductId`s, not objects), [OrderLine.cs](../../src/Ordering.Domain/Orders/OrderLine.cs), [Customer.cs](../../src/Ordering.Domain/Customers/Customer.cs), [StockItem.cs](../../src/Inventory.Domain/Stock/StockItem.cs), [StockReservation.cs](../../src/Inventory.Domain/Reservations/StockReservation.cs). Teaching text: [aggregates-and-consistency-boundaries.md](../03-domain-layer/aggregates-and-consistency-boundaries.md), [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md).

## Context

A transaction should protect a business rule, and nothing more. The tempting model is one big graph: `Customer` owns `Orders` own `Lines` own `Product`. It loads everything, locks everything and conflicts with every concurrent writer.

## Decision

- An aggregate contains exactly what must be consistent *together*. `Order` contains its `OrderLine`s (the total and the order limit are invariants over all lines); it does **not** contain the customer or the product.
- Aggregates refer to each other **by id only**.
- **One aggregate per transaction.** The single, documented exception is Inventory's all-or-nothing reservation ([ADR-0014](adr-0014-all-or-nothing-stock-reservation.md)).
- Anything that spans aggregates is eventually consistent and goes through events ([ADR-0010](adr-0010-domain-events-dispatched-before-commit.md), [ADR-0016](adr-0016-orchestrated-saga-inbox-and-timeout.md)).

## Why

- Small aggregates load fast, conflict rarely, and are easy to test.
- The version token ([ADR-0020](adr-0020-manual-version-concurrency-token.md)) guards the whole aggregate, so its size is also its contention surface.
- Id references keep the door open for extracting a context later: an id crosses a process boundary, an object graph does not.

## Alternatives considered

- **Large aggregate (`Customer` with its `Orders`).** Simple navigation, terrible concurrency, loads the history of a customer to add one line.
- **Navigation properties across aggregates.** Convenient in EF, but it silently loads and modifies other aggregates.
- **Domain services reading other aggregates inside the transaction.** Used sparingly: pricing receives values (a `PriceQuote`), not repositories.

## Consequences

- No "order.Customer.Name": the read side joins by id for display ([ADR-0008](adr-0008-reads-bypass-the-aggregate.md)). Rules that need another aggregate's data receive it as an argument ([ADR-0004](adr-0004-outside-values-enter-as-arguments.md)).
- Existence of a referenced aggregate is checked in the Application layer (a level-2 check), not by the type system.
- Cross-aggregate rules become sagas or policies, which is more machinery than a join.

## Common mistakes

- Putting a list of orders inside `Customer` "for convenience".
- Making an aggregate big because "they are always loaded together". That is a read concern.
- Updating two aggregates in one handler and calling it a transaction rule.

## What would change in production

Same shape. Measure real contention before deciding an aggregate is too big or too small.

## Related documents

[Aggregates and consistency boundaries](../03-domain-layer/aggregates-and-consistency-boundaries.md) · [Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [ADR-0014](adr-0014-all-or-nothing-stock-reservation.md) · [ADR-0010](adr-0010-domain-events-dispatched-before-commit.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
