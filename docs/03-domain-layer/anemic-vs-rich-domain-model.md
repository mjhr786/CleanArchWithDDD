# Anemic vs rich domain model

> Question this answers: *what is wrong with "entities with getters and setters plus a service", and what does the alternative buy us?*
> This is the most important document in the section: it shows a **real bug** the usual style allows and our model prevents.

## Context

Most .NET developers learned this layout (it is how scaffolding and many tutorials work):

- entity classes = data holders: public getters and setters, no behaviour;
- `OrderService` = all the logic, working on those entities;
- validation = a separate validator, or a few `if`s in the service.

Martin Fowler named it the **anemic domain model**: it looks like an object model but has no behaviour in the objects, which is procedural code with extra steps. We choose the opposite, a **rich domain model**: data and the rules that protect it live together.

## Decision

Behaviour lives **in the aggregate**. Services (Application layer, later) only *coordinate*: load, call a method, save.

### Before: anemic (illustrative snippet, not code in this repo)

```csharp
public class Order
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public OrderStatus Status { get; set; }
    public decimal Total { get; set; }
    public List<OrderLine> Lines { get; set; } = new();
    public string? ShippingAddress { get; set; }
}

public class OrderLine
{
    public string Sku { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public class OrderService
{
    private readonly IOrderRepository _orders;
    public OrderService(IOrderRepository orders) => _orders = orders;

    public void AddLine(Guid orderId, string sku, decimal price, int qty)
    {
        var order = _orders.Get(orderId);
        if (order.Status != OrderStatus.Draft)               // rule 1, copied here...
            throw new Exception("Order is not editable");
        if (qty <= 0) throw new Exception("Bad quantity");
        order.Lines.Add(new OrderLine { Sku = sku, UnitPrice = price, Quantity = qty });
        order.Total = order.Lines.Sum(l => l.UnitPrice * l.Quantity);
        _orders.Save(order);
    }

    public void Ship(Guid orderId)
    {
        var order = _orders.Get(orderId);
        order.Status = OrderStatus.Shipped;                  // ...but forgotten here
        _orders.Save(order);
    }
}
```

### After: ours ([Order.cs](../../src/Ordering.Domain/Orders/Order.cs))

```csharp
public Result Ship(DateTimeOffset now)
{
    var next = OrderStateMachine.Fire(Status, OrderTrigger.Ship);   // the ONLY place that knows the rules
    if (next.IsFailure) return next;
    Status = next.Value;                                            // private setter
    Raise(new OrderShipped(Id, now));
    return Result.Success();
}

private Result EnsureEditable() =>
    Status == OrderStatus.Draft ? Result.Success() : Result.Failure(OrderErrors.OrderNotEditable);
```

### Side by side

| | Anemic | Rich (ours) |
|---|---|---|
| Where the rules live | In every service method that remembers them | In the aggregate; one place per rule |
| Can an invalid object exist? | Yes: `new Order { Status = Shipped, Lines = {} }` | No: private constructor, factory, no setters |
| Total | A stored column someone must recalculate | Derived from lines; cannot disagree (INV-ORD-11) |
| Adding a second entry point (admin tool, import job, API v2) | Re-implement the rules, or miss one | Call the same method, get the same rules |
| What tests need | Mock repository + service + fixtures | `new Order` and a call, no mocks |
| How rules are discovered | Read every service | Read the aggregate: [INV-ORD-01..13](../01-strategic-design/aggregates-and-invariants.md) |

## A bug the anemic model allows, and ours prevents

**The story.** The business rule is *"lines may only change while the order is a draft"* (INV-ORD-05). The developer implements it in `OrderService.AddLine` (see `if (order.Status != Draft)` above). Months later:

1. Support asks for an admin screen to fix typos in quantities. A second developer writes `AdminService.SetQuantity(orderId, sku, qty)`. They never saw the check in `AddLine`, because it isn't *attached to the data*.
2. Support "fixes" an order that the warehouse already **confirmed and is picking**. Quantity 2 becomes 20. `order.Total` is not updated (it is a stored field; `SetQuantity` forgot `RecalculateTotal`).
3. Inventory reserved 2 units when the order was submitted, and nobody told it. The warehouse ships 20, or ships 2 to a customer billed for 20, depending on which number they trust. The `Total` and the lines now disagree and **no code path flags it**.

A second variant: because `Status` has a public setter and `Ship` only sets it, `AdminService.Cancel` can set `Status = Cancelled` on an order that is already `Shipped`; the customer is refunded for goods that were delivered. Nothing checks "cancel only before shipped" (INV-ORD-07) because that rule lives in a different service method.

**In our model both bugs are impossible to write:**

- `AdminService` has no way to reach `UnitPrice`, `Quantity` or `Status`: they have no public setters, `Lines` is read-only and `OrderLine.ChangeQuantity` is `internal`. The only route is `order.ChangeLineQuantity(...)`, which starts with `EnsureEditable()`, so a confirmed order answers `OrderNotEditable`. Test: `INV_ORD_05_changing_a_quantity_is_rejected_unless_the_order_is_a_draft` in [Invariants_01_to_05.cs](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_01_to_05.cs).
- Cancelling a shipped order returns `OrderAlreadyShipped`. Test: `INV_ORD_07_a_shipped_order_cannot_be_cancelled` in [Invariants_06_to_13.cs](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_06_to_13.cs).
- `Total` cannot be forgotten: it has no setter and is computed from the lines (`INV_ORD_11_the_total_follows_every_change_to_the_lines`).
- And if a future developer *adds* a public setter "just to make it work", the [architecture test](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) fails the build (we tried it: `Order.Status has a public setter`).

The difference is not the amount of discipline; it's that the rich model makes the **wrong thing hard to write** instead of relying on everyone remembering the right thing.

## Why

- Rules are attached to the data they protect, so they apply to **every** caller, forever.
- The model reads like the business ("an order *can be cancelled before it ships*"), so domain experts can review the code.
- Complexity concentrates where it belongs (the core subdomain), and services stay thin.

## Alternatives considered

- **Anemic model + validators (FluentValidation).** Validators run only if called. Fine for input shape, wrong for invariants.
- **Anemic model + database constraints.** Good as a last line of defence (and we will add some), but a `CHECK` constraint cannot express "status transitions" nicely and reports failures as exceptions, far from the domain language.
- **Transaction scripts for simple CRUD.** Legitimate for supporting/generic subdomains (see [domain-overview.md](../01-strategic-design/domain-overview.md)). Not for the core subdomain, where rules change and multiply.

## Trade-offs

- More up-front design; trivial CRUD feels heavier.
- ORMs prefer public setters and parameterless constructors; Infrastructure has to map private state (private constructor, backing fields, converters). That is a cost we pay in one place, itemised in [persistence-ignorance-and-ef-mapping.md](../05-infrastructure/persistence-ignorance-and-ef-mapping.md).
- Aggregates must be loaded whole to run their rules, so design them small ([aggregates-and-consistency-boundaries.md](aggregates-and-consistency-boundaries.md)).
- Reads are not served from aggregates; reporting goes through read models.
- A rich model is not automatically a *good* model. Wrong boundaries or rules in the wrong place still hurt.

## Common mistakes

- Leaving `public set` "for EF" or for "convenience", which silently turns the model anemic again.
- Aggregates full of `GetX/SetX` methods: setters in disguise (`SetStatus(...)`). Name methods after business actions (`Confirm`, `Ship`), never after fields.
- Moving *all* logic into the entity, including loading data or calling other services.
- Treating the service layer as where "real" logic goes, "because it's easier to test".
- Believing a rich model means no services: coordination (transactions, loading, dispatching events) is the Application layer's job.

## Exercise for the reader

1. In a scratch branch, make `OrderLine.Quantity` public-settable and `Order.Lines` a `List<OrderLine>`. Run `dotnet test`: which architecture tests fail, and which *domain* tests still pass (and therefore give false comfort)?
2. Write the anemic `OrderService.SetQuantity` for real in a scratch file and then try to make the stored `Total` stale. Now write the smallest change to our `Order` that lets someone do the same. Why is there no such change?
3. Pick one rule from [INV-ORD-01..13](../01-strategic-design/aggregates-and-invariants.md) and list every place in an anemic system that would need to remember it.

## Related documents

[Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Domain overview: Ordering](../01-strategic-design/domain-overview.md) · [Persistence ignorance and the EF Core mapping](../05-infrastructure/persistence-ignorance-and-ef-mapping.md) · [Aggregates and consistency boundaries](aggregates-and-consistency-boundaries.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
