# How to read this section (for N-tier / CRUD developers)

This section contains **no tables, no controllers, no classes**. That is deliberate. In a traditional N-tier application you start from the database schema and work upwards; here we start from **business language and business rules** and work downwards. Everything in [01-strategic-design](.) is about *what the business means* before we decide *how to store it*.

> Status: this section was written *before* the code, and the code now exists. Where a name appears in `code font` it is a real member; follow the links in the later sections ([03-domain-layer](../03-domain-layer/entities-vs-value-objects.md)) to see it.

## Suggested reading order

1. This page.
2. [domain-overview.md](domain-overview.md): the business scenario, actors, and which parts matter most.
3. [ubiquitous-language.md](ubiquitous-language.md): the agreed vocabulary. Read it before the others; every later doc uses these exact words.
4. [event-storming.md](event-storming.md): what happens in the business, in time order.
5. [bounded-contexts-and-context-map.md](bounded-contexts-and-context-map.md): where the model is split and how the parts talk.
6. [aggregates-and-invariants.md](aggregates-and-invariants.md): the consistency rules the code must protect. This is the doc the Domain code is built from.

## One concrete example: "add an item to an order"

### The database-first / anemic way (what most of us have written)

1. Design tables: `Orders(Id, CustomerId, Status varchar, Total decimal)` and `OrderLines(Id, OrderId, ProductId, Quantity)`.
2. Generate entities with public getters and setters. They hold data and no behaviour.
3. Put the rules in a service:

```text
// Illustrative sketch of the anemic style. This is NOT in the repo.
OrderService.AddItem(orderId, productId, qty):
    order = db.Orders.Find(orderId)
    if qty <= 0 -> throw
    if order.Status != "Draft" -> throw        // string compare, easy to typo
    product = db.Products.Find(productId)
    line = new OrderLine { ProductId = productId, Quantity = qty }
    order.Lines.Add(line)
    order.Total = order.Lines.Sum(l => l.Quantity * l.Product.Price)   // live price!
    db.SaveChanges()
```

What goes wrong over time:

- **Rules live in many places.** The "only in Draft" check is in `AddItem`, but someone adds `RemoveItem` and forgets it. Nothing stops `order.Status = "Shipped"` from anywhere.
- **Prices change history.** The line has only a `ProductId`; the total is computed from the *current* product price. When the product price changes next week, last month's order total changes. That is a financial bug.
- **The model can be invalid.** An `Order` with zero lines, mixed currencies, or a negative quantity is a perfectly legal object. Validity depends on every caller remembering the rules.
- **The vocabulary is the schema.** Support says "cancel", the code says `Status = 5`.

### The approach in this repo

Start with the business sentence: *"When a customer adds a product to a draft order, we record the price as it was at that moment. Quantity must be positive, all lines must share one currency, the total may not exceed the limit, and nothing can be added after the order is submitted."*

That sentence becomes:

- A **term** in [ubiquitous-language.md](ubiquitous-language.md): *Add line*, *Unit price (snapshot)*, *Order limit*.
- **Numbered invariants** in [aggregates-and-invariants.md](aggregates-and-invariants.md): INV-ORD-02, 03, 04, 05, 08.
- **One place** that enforces them: the `Order` aggregate root, through a method (the method [`Order.AddLine`](../../src/Ordering.Domain/Orders/Order.cs)). The only way to add a line is to call it, so the rules cannot be bypassed.

```text
// Illustrative sketch. Real code arrives in the Domain phase.
order.AddLine(sku, productName, unitPrice /* Money snapshot */, quantity)
    // checks: Draft only, quantity > 0, same currency, total <= limit, no duplicate SKU
    // then raises: OrderLineAdded
```

The caller cannot set `Status`, cannot set a negative quantity, and cannot skip the currency check, because the properties are not settable. The price is a **copy stored on the line**, so history never changes.

## Vocabulary bridge

| You are used to | In this section it is called | Why the difference matters |
|---|---|---|
| Entity / table / model | **Aggregate** (a cluster of objects changed together) | The unit of consistency, not just a row |
| DTO with validation attributes | **Value object** (immutable, equal by value) | Validity is built in; it cannot exist invalid |
| `OrderService` with `if` checks | **Invariant** inside the aggregate | Rules sit next to the data they protect |
| Foreign key across everything | **Reference by ID** between aggregates | Keeps transactions small and contexts separable |
| Joining to the live `Products` table | **Snapshot** (copy of data at a point in time) | History does not change when Catalog changes |
| Call the other service, in the same transaction | **Domain event** + eventual consistency | Ordering does not wait for Inventory |
| Status enum set by anyone | **State machine** with named transitions | Only legal transitions exist as methods |

## Things to watch for while reading

- **Nothing here mentions a table.** If you catch yourself asking "which table is this?", rephrase to "which business fact is this?".
- **Words are chosen on purpose.** *Submit* and *Confirm* are different things; so are *Product* in Catalog and in Ordering. The glossary says why.
- **Bold numbers like INV-ORD-04 are contracts.** Each one becomes at least one unit test later.
- **"Eventually" is a feature, not a bug.** After `OrderSubmitted`, the order is not confirmed until Inventory answers. The design handles the waiting period explicitly.

## Common misreadings

1. *"An aggregate is the same as a table or an EF entity."* It is a consistency boundary. It happens to be persisted with EF, but its shape is driven by invariants.
2. *"More aggregates connected by object references is more realistic."* The opposite: we reference other aggregates **by ID only**.
3. *"Bounded contexts are microservices."* Here they are modules in one deployable. The boundary is in the model and the dependencies, not in the network.
4. *"This is over-engineered for an order system."* For a pure data-entry app, it would be. The pay-off comes from rules that change, rules that must hold forever, and teams that must stay in sync. We call out where a real system would need *more* in each document.
5. *"We'll do the design later, after the code works."* The glossary and the invariants are the specification the tests are written against. Changing them later costs the most.

## Common mistakes in applying this section

- Starting the code before the glossary is agreed, then having five names for the same thing.
- Treating the docs as a one-off. If code and docs disagree, one of them is a bug. Update both in the same phase.
- Copying the *tactical* patterns (aggregates, value objects) onto simple CRUD areas that do not have real invariants. Not every table needs an aggregate.

## Related documents

[Ubiquitous language: Ordering](ubiquitous-language.md) · [Aggregates and invariants](aggregates-and-invariants.md) · [Entities vs value objects](../03-domain-layer/entities-vs-value-objects.md) · [Domain overview: Ordering](domain-overview.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
