# Domain services and specifications

> Question this answers: *where does business logic go when it doesn't belong to one entity, and how do we name and reuse a business rule?*
> Code: [OrderPricingPolicy](../../src/Ordering.Domain/Orders/OrderPricingPolicy.cs), [Specification&lt;T&gt;](../../src/Ordering.Domain/Abstractions/Specification.cs) and the [specifications](../../src/Ordering.Domain/Orders/Specifications/).

## Context

Most rules fit on an aggregate (`Order.AddLine` enforces "one line per SKU"). Two situations don't fit:

1. **A calculation needs facts from more than one aggregate.** A loyalty discount depends on the order's total *and* the customer's tier.
2. **A rule is used in several places**, for example both to check one order in memory and to *find* all matching orders in a query.

## Decision

### 1. Domain service: `OrderPricingPolicy`

`OrderPricingPolicy.Quote(Order, Customer)` returns a [`PriceQuote`](../../src/Ordering.Domain/Orders/PriceQuote.cs) (subtotal, discount, payable).

**Why a domain service and not a method on `Order`?**

- `Order` deliberately does not know `Customer` (reference by ID only: [aggregates-and-consistency-boundaries.md](aggregates-and-consistency-boundaries.md)). A method `order.CalculatePrice(customer)` would drag the second aggregate into the first and invite `order.Customer.Tier` style coupling.
- It isn't a method on `Customer` either: a customer has no business knowing about orders' lines.
- It is *domain* logic ("Gold customers get 10%"), so it must not live in the Application layer or the API, where it would be copied and drift. Application code **orchestrates** (load order, load customer, call policy); the **rule** stays in the Domain.

Properties of a good domain service, all visible in the class:

| Property | In our code |
|---|---|
| Stateless | no fields; same inputs give same output |
| Named in domain language | "pricing policy", "quote" |
| Takes domain objects, returns domain objects | `Order`, `Customer` in, `Result<PriceQuote>` out |
| Doesn't load or save anything | no repositories, no `DbContext`; the caller supplies both aggregates |
| Doesn't mutate | quoting leaves `Order.Total` untouched and raises no events (tested) |

**It deliberately does not change the invariants.** INV-ORD-11 says the order total is the sum of its lines, so the discount is *not* stored on the order; it is applied on top, in a quote. If the business later needs the discount frozen onto the order at submit time, that is a new invariant with a new snapshot (compare INV-ORD-08), not something to sneak into this service. Programming errors (quoting an order for the wrong customer) throw; an empty order returns the `EmptyOrder` failure. Discount rates are a `switch` here; a real system would read a price list (see "what would change").

Tests: [OrderPricingPolicyTests](../../tests/Ordering.Domain.UnitTests/Services/OrderPricingPolicyTests.cs).

> The strategy documents did not mention discounts. This service is a *teaching* addition that touches no invariant. If you don't want a discount feature, nothing else depends on it.

### 2. Specification: a named, reusable business rule

A [`Specification<T>`](../../src/Ordering.Domain/Abstractions/Specification.cs) wraps a rule as an `Expression<Func<T, bool>>`:

```csharp
public sealed class OpenOrderSpecification : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() =>
        order => order.Status != OrderStatus.Shipped && order.Status != OrderStatus.Cancelled;
}
```

- **In memory**: `spec.IsSatisfiedBy(order)`.
- **As a query**: `IOrderRepository.ListAsync(spec)` ([IOrderRepository](../../src/Ordering.Domain/Orders/IOrderRepository.cs)). Infrastructure can pass `spec.ToExpression()` to EF's `Where(...)`, so the *same definition* decides both. Because it's an expression tree, not a compiled delegate, the database can translate it. (Our unit test proves the expression works with `IQueryable`.)
- **Composable**: `new OpenOrderSpecification().And(new OrderPlacedByCustomerSpecification(ada))`, also `Or`, `Not`. See [SpecificationTests](../../tests/Ordering.Domain.UnitTests/Specifications/SpecificationTests.cs).

A subtle point: the same fact ("open = not shipped and not cancelled") also exists in the [state machine](../../src/Ordering.Domain/Orders/OrderStateMachine.cs). A database cannot call our C# method, so the expression repeats it. We keep them honest with a test: *an order satisfies `OpenOrderSpecification` exactly when it can still be cancelled* (`the_open_rule_agrees_with_the_state_machine_...`). Known duplication, guarded by a test, is a reasonable engineering trade.

## Why

- **Domain service**: keeps logic in the domain model without distorting aggregate boundaries.
- **Specification**: the rule has a *name* a business person can say ("open orders"), is written once, and is testable without a database.

## Alternatives considered

- **Put the discount in `Order` with a `Customer` parameter.** Couples aggregates and makes `Order` depend on a concept (loyalty) irrelevant to its invariants.
- **Put it in an application service.** Then the Application owns business rules, and the next handler that needs a price copies the code.
- **Static helper class.** Works, but hides dependencies and can't be swapped; with a stateless instance the Application layer can later register and inject it.
- **Query methods on the repository** (`GetOpenOrdersForCustomer`). Simple and often right! The cost is one method per combination. Specifications win when criteria combine freely; repository methods win for a handful of fixed queries. Don't introduce either until you need it.
- **`Func<T, bool>` specifications.** Easier, but cannot be translated to SQL, so the repository would load everything and filter in memory.

## Trade-offs

- Expression trees limit what you can write in a specification (no calling your own methods, no `Money` arithmetic the provider can't translate). Complex rules may need to be computed in memory or in a read model.
- `Specification<T>` is an abstraction to learn; for two or three queries a plain repository method is less code.
- A domain service is easy to over-use. If the logic needs only one aggregate's data, it belongs on that aggregate.

## What would change in production

- Pricing would read a **price list or promotion rules** (Catalog or a Pricing context), handle currency conversion, stacking and expiry, and quotes would be *stored* with a validity time.
- Specifications used by EF must be verified against the provider's translation (done: `OrderRepository.ListAsync` translates them to SQL, see [repository-and-unit-of-work.md](../05-infrastructure/repository-and-unit-of-work.md); only expressions EF can translate are allowed).

## Common mistakes

- A "service" that is really a pile of procedures operating on a data-only entity (the anemic model; see [anemic-vs-rich-domain-model.md](anemic-vs-rich-domain-model.md)).
- Domain services that call repositories or the clock, making them untestable without mocks.
- Putting a single-aggregate rule in a domain service "for consistency".
- Specifications that hide side effects or use non-translatable calls.
- Treating "Service" as a dumping ground: if the name is `OrderManager` or `OrderHelper`, the concept hasn't been named yet.

## Exercise for the reader

1. Add a `HighValueOrderSpecification(Money threshold)`. Notice what goes wrong when you write `order.Total.Amount > threshold.Amount` (`Total` is derived and nullable). How would you make it translatable? (Hint: what would a read model store?)
2. Extend `OrderPricingPolicy` with "orders over 200 get a further 2%". Where do the tests go, and does `Order` change?
3. Write a specification for "orders awaiting confirmation that have been Submitted for more than 24 hours". What data does `Order` lack to express it, and should you add it to `Order` or to a read model?

## Related documents

[Aggregates and consistency boundaries](aggregates-and-consistency-boundaries.md) · [Repositories and the unit of work](../05-infrastructure/repository-and-unit-of-work.md) · [Anemic vs rich domain model](anemic-vs-rich-domain-model.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
