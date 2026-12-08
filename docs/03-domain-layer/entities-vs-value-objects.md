# Entities vs value objects

> Question this answers: *when is a thing an "entity" and when is it a "value object", and why does the code treat them so differently?*
> Prerequisites: [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md) (the model), [ubiquitous-language.md](../01-strategic-design/ubiquitous-language.md).

## Context

Every concept in the model has to be represented as a class. The most common beginner mistake is to give every class an `Id` and a bag of setters ("everything is a table row"). DDD asks a sharper question first: **does it matter *which one* it is, or only *what it is*?**

## Decision

| | **Entity** | **Value object** |
|---|---|---|
| Defined by | **Identity** (an Id that outlives changes) | **Its values** (nothing else) |
| Equality | Same type + same Id | All values equal |
| Mutable? | State changes over time, only through methods | **Never**: replace it with a new one |
| Our base class | [`Entity<TId>`](../../src/Ordering.Domain/Abstractions/Entity.cs) | [`ValueObject`](../../src/Ordering.Domain/Abstractions/ValueObject.cs) |
| Examples here | [`Order`](../../src/Ordering.Domain/Orders/Order.cs), [`OrderLine`](../../src/Ordering.Domain/Orders/OrderLine.cs), [`Customer`](../../src/Ordering.Domain/Customers/Customer.cs) | [`Money`](../../src/Ordering.Domain/Shared/Money.cs), [`Quantity`](../../src/Ordering.Domain/Shared/Quantity.cs), [`Sku`](../../src/Ordering.Domain/Shared/Sku.cs), [`Currency`](../../src/Ordering.Domain/Shared/Currency.cs), [`ShippingAddress`](../../src/Ordering.Domain/Orders/ShippingAddress.cs), [`CancellationReason`](../../src/Ordering.Domain/Orders/CancellationReason.cs), [`OrderLimits`](../../src/Ordering.Domain/Orders/OrderLimits.cs) |

Three rules we apply everywhere:

1. **Value objects are created valid and can never become invalid.** The constructor is private; a static `Create` returns a [`Result`](../../src/Ordering.Domain/Results/Result.cs) for input that can legitimately be wrong (`Quantity.Create(0)` fails with `InvalidQuantity`, INV-ORD-02). Code that *holds* a `Quantity` never re-checks it.
2. **Identities are strongly typed.** [`OrderId`](../../src/Ordering.Domain/Orders/OrderId.cs), [`OrderLineId`](../../src/Ordering.Domain/Orders/OrderLineId.cs), [`ProductId`](../../src/Ordering.Domain/Orders/ProductId.cs) and [`CustomerId`](../../src/Ordering.Domain/Customers/CustomerId.cs) are `readonly record struct`s wrapping a `Guid`. The compiler now refuses `AddLine(orderId, ...)` where a `ProductId` is expected, which a bare `Guid` would accept silently. They cost no allocation and get value equality from the record.
3. **Arithmetic belongs to the value.** `Money.Add` checks currency, rounds, and never goes negative, so nobody writes `a.Amount + b.Amount` and forgets the currency.

Worked example: compare two `Money` values and two `Order`s.

```csharp
Usd(10m) == Usd(10m)                    // true: same values, the instances don't matter
Order.StartDraft(id, c, now) == other   // true only if other has the same OrderId
```

Both are tested: [MoneyTests](../../tests/Ordering.Domain.UnitTests/ValueObjects/MoneyTests.cs), [SmallValueObjectTests](../../tests/Ordering.Domain.UnitTests/ValueObjects/SmallValueObjectTests.cs), and `two_orders_are_equal_when_they_have_the_same_identity` in [OrderAggregateShapeTests](../../tests/Ordering.Domain.UnitTests/Orders/OrderAggregateShapeTests.cs).

### Is `OrderLine` an entity or a value object?

It has an `OrderLineId`, and its quantity changes while it stays "the same line", so it is an **entity**, but one that exists only inside an `Order`. Its constructor and `ChangeQuantity` are `internal`: code outside the Domain assembly cannot create or modify a line, only the `Order` can (tested in `the_line_constructor_and_quantity_change_are_internal_...`). Its identity is *local*: `OrderLineId` only means something within one order.

## Why

- Entities answer "which one?"; getting that wrong gives bugs like two customers merged because they have the same name.
- Value objects remove a whole class of bugs (invalid state, aliasing). Because they are immutable you can share them freely: `OrderLine.UnitPrice` is the very `Money` instance the caller passed in and nobody can change it, which is what makes the price snapshot (INV-ORD-08) trivially safe.
- Moving validation *into* the type means a rule is written once instead of at every call site (compare the anemic version in [anemic-vs-rich-domain-model.md](anemic-vs-rich-domain-model.md)).

## Alternatives considered

- **Primitives everywhere** (`decimal price`, `string currency`, `int quantity`). Smallest code, but "primitive obsession": validation is scattered, and `decimal` can't tell dollars from euros.
- **`record` types as value objects.** C# records give value equality, but they allow `with` expressions that bypass validation (`quantity with { Value = -1 }`). We use records only for things that carry no rules (events, [`PriceQuote`](../../src/Ordering.Domain/Orders/PriceQuote.cs)) and for IDs.
- **`record struct` for `Money`.** Tempting, but `default(Money)` would produce an invalid object (null currency) that skips the factory.
- **One shared `Entity` with `int` ids.** Database-generated ids mean an entity has no identity until it is saved, which breaks creating an aggregate in memory and raising events before persistence.

## Trade-offs

- More types and more small files than a table-shaped model.
- `default(OrderId)` exists (struct) and is an empty Guid. We guard where it matters (`Order.StartDraft` throws) rather than pretend it can't exist.
- EF Core needs value converters / owned types for all of this. That cost is paid in Infrastructure, and deliberately not in the Domain ([persistence-ignorance-and-ef-mapping.md](../05-infrastructure/persistence-ignorance-and-ef-mapping.md)).
- `Money` rounds to 2 decimals for every currency. Real currencies differ (JPY has none, KWD has three).

## Common mistakes

- A public setter on a value object ("just for EF"). The [architecture test](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) fails the build for public `set` and `init`.
- Giving a value object an `Id`. If you need an id to tell two equal-looking ones apart, it is an entity.
- Treating equality of entities as "all fields equal". Two orders with identical lines are still two orders.
- Using a `Guid` or `int` for a foreign aggregate's id and passing it to the wrong parameter.
- Comparing `Money.Amount` directly, ignoring `Currency`.

## Exercise for the reader

1. Add a `Percentage` value object (0 to 100, `Create` returns a `Result`) and use it in [`OrderPricingPolicy`](../../src/Ordering.Domain/Orders/OrderPricingPolicy.cs) in place of the raw `decimal` rate. Write the equality and validation tests first.
2. Try to make `Quantity` a `record` with a public `Value { get; init; }`. Run the tests and read which architecture rule fails and why.
3. Decide: is `ShippingAddress` an entity or a value object if the business wants an *address book* where customers edit "Home"? (Hint: what changes about identity?)

## Related documents

[Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Ubiquitous language: Ordering](../01-strategic-design/ubiquitous-language.md) · [Anemic vs rich domain model](anemic-vs-rich-domain-model.md) · [Persistence ignorance and the EF Core mapping](../05-infrastructure/persistence-ignorance-and-ef-mapping.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
