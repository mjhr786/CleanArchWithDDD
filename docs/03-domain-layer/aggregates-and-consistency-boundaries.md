# Aggregates and consistency boundaries

> Question this answers: *what is an aggregate, why is ours so small, and why is the customer only an ID?*
> Builds on [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md), which lists the rules; this document shows how the code enforces them.

## Context

An order has lines, a customer, products, stock and a shipment. If every relationship were an object reference, loading one order could load half the database, and any change could in theory touch any of it. We need to decide **what must be consistent at the same instant**, and draw a line around exactly that.

## Decision

1. **`Order` is the aggregate root; `OrderLine` lives inside it.** Nothing outside the aggregate holds a reference to a line. All changes go through [`Order`](../../src/Ordering.Domain/Orders/Order.cs): `AddLine`, `ChangeLineQuantity`, `RemoveLine`, `SetShippingAddress`, `Submit`, `Confirm`, `Ship`, `Cancel`.
2. **Everything outside is referenced by ID.** `Order` holds a [`CustomerId`](../../src/Ordering.Domain/Customers/CustomerId.cs), and each line holds a `ProductId` plus a snapshot (name, price). [`Customer`](../../src/Ordering.Domain/Customers/Customer.cs) is a **separate aggregate**; `Order` has no property of type `Customer` (a test checks this: `an_order_refers_to_its_customer_by_id_only`).
3. **One command changes one aggregate in one transaction.** Effects on other aggregates and contexts happen later, through [domain events](domain-events.md), and are eventually consistent.
4. **The root enforces every invariant** (INV-ORD-01..13), and protects its internals:
   - no public setters; `Status` is `{ get; private set; }`;
   - `Lines` is an `IReadOnlyCollection<OrderLine>` over a private list;
   - derived values (`Total`, `Currency`, `LineTotal`) are computed from the lines and never stored, so they cannot drift (INV-ORD-03, -11);
   - there is a private parameterless constructor for the persistence layer and a *static factory*, `Order.StartDraft`, for everyone else.

### How the invariants are guarded: one method, read in full

```csharp
// Order.AddLine (abridged): the order of checks is the order of the rules.
var editable = EnsureEditable();                       // INV-ORD-05  Draft only
if (_lines.Any(line => line.Sku == sku)) ...           // INV-ORD-09  one line per SKU
if (Currency is not null && unitPrice.Currency != Currency) ...   // INV-ORD-03
var newTotal = (Total?.Amount ?? 0m) + line.LineTotal.Amount;
if (limits.IsExceededBy(newTotal)) ...                 // INV-ORD-04
_lines.Add(line);                                      // only now does state change
Raise(new OrderLineAdded(...));                        // and only now is an event raised
```

A rejected call changes nothing and raises nothing. That is why every negative test also asserts the order is unchanged. Tests: [Invariants_01_to_05.cs](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_01_to_05.cs), [Invariants_06_to_13.cs](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_06_to_13.cs).

### The state machine is a table, not scattered `if`s

[`OrderStateMachine`](../../src/Ordering.Domain/Orders/OrderStateMachine.cs) holds the whole life cycle in one dictionary of `(status, trigger) -> status`. `Submit`, `Confirm`, `Ship` and `Cancel` each ask it first, then do their own extra checks, and only then assign the new status. The test [StateMachineTests](../../tests/Ordering.Domain.UnitTests/Orders/StateMachineTests.cs) walks **every status x action pair** (20) against a table written separately from production code, so a typo in either shows up as a failure.

## Why

- **Small aggregates mean small transactions.** One order is loaded, changed and saved. Two customers ordering at the same time never block each other because they touch different aggregates.
- **Reference by ID keeps contexts apart.** If `Order` held a `Product`, the order would change whenever Catalog changed the price, which would break INV-ORD-08 (price is a snapshot).
- **Invariants need data that is consistent *together*.** "Total never exceeds the limit" needs all lines at once, so lines are inside. "Customer has fewer than N open orders" needs *other orders*, so it cannot be an Order invariant; it would be a separate policy.
- **Rule of thumb:** if two things do not have to be consistent in the same instant, they are not in the same aggregate.

## Alternatives considered

- **`OrderLine` as its own aggregate.** Rejected: the rules span lines (one currency, one SKU each, total limit).
- **`Order` holds `Customer` and `Product` objects.** Rejected: big loads, locking contention, and a coupled model.
- **Public setters plus an `OrderValidator`.** Rejected: validation can be skipped; see [anemic-vs-rich-domain-model.md](anemic-vs-rich-domain-model.md).
- **Let the application layer call `order.Lines.Add(...)`.** Rejected: [the architecture tests](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) forbid mutable collection exposure.

## Trade-offs

- Showing "Ada's order with product images" needs a **read model** that joins by ID. Aggregates are for *changing* state, not for reporting.
- Rules across aggregates (loyalty discount, "max open orders") become domain services or policies with their own consistency story ([domain-services-and-specifications.md](domain-services-and-specifications.md)).
- Concurrent edits to the *same* order must be detected: optimistic concurrency with a version token, built in Infrastructure ([optimistic-concurrency.md](../05-infrastructure/optimistic-concurrency.md); it bumps the order's version even when only a line changed).
- A very large order would be slow to load as a whole. We assume an order has few lines; a real system would cap them.

## Common mistakes

- Making the aggregate bigger "in case a rule needs it later". Add data only when an invariant needs it.
- Returning `List<OrderLine>` from the root, so callers add lines directly.
- Modifying two aggregates in one transaction ("just this once").
- Letting the application layer implement a rule (`if (order.Status == Draft) order.Lines.Add(...)`).
- Raising events or changing state *before* the last check passed.
- Exposing the child entity's mutators publicly (`OrderLine.ChangeQuantity` is `internal` for this reason).

## Exercise for the reader

1. Add the rule "an order may have at most 20 lines" as INV-ORD-14: write the failing test, add a `TooManyLines` error to [`OrderErrors`](../../src/Ordering.Domain/Orders/OrderErrors.cs), then make it pass in `AddLine`. Which other method must *not* be affected?
2. Try to write a test that adds a line to a *submitted* order without going through `Order`. Why can't you? (Look at the constructor of `OrderLine`.)
3. Explain why "a customer may have at most 3 open orders" cannot be an invariant of `Order`. Where would you enforce it, and what race condition would remain?

## Related documents

[Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Domain events](domain-events.md) · [Anemic vs rich domain model](anemic-vs-rich-domain-model.md) · [Domain services and specifications](domain-services-and-specifications.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
