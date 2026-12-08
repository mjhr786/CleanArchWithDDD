# Ubiquitous language: Ordering

> The glossary is the vocabulary used **in conversation, in docs, and in code**. If a word is not here, do not invent a synonym; add it here first.
> "Used in code as" gives **planned** names. They become links when the code exists.
> Context column: **ORD** = Ordering, **CAT** = Catalog, **INV** = Inventory, **All** = same meaning everywhere.

## Core glossary

| Term | Context | Meaning | Used in code as |
|---|---|---|---|
| **Order** | ORD | A customer's request to buy a set of products, from the first draft until it is shipped or cancelled. The unit we protect with business rules. | `Order` (aggregate root), `OrderId` |
| **Customer** | ORD | The person who places orders. Ordering knows only their identity, nothing else about them. | `CustomerId` (value object) |
| **Draft** | ORD | The editable state of a new order; the only state where lines can change. | `OrderStatus.Draft` |
| **OrderLine** | ORD | One line of an order: one product (by SKU), a quantity, and the unit price captured when the line was added. | `OrderLine` (entity inside `Order`) |
| **Quantity** | ORD | How many units of a product a line holds. Always greater than zero. | `Quantity` (value object) |
| **Money** | ORD | An amount of money together with its currency. Never a bare number. Two amounts in different currencies can't be added. | `Money` (value object) |
| **Currency** | ORD | The currency of a price, an order, a total. One order has one currency. | `Currency` (value object, ISO 4217 code) |
| **Unit price** (price snapshot) | ORD | The price of one unit **as it was when the line was added**. Does not change if Catalog changes the price. | `OrderLine.UnitPrice` |
| **Line total** | ORD | Unit price × quantity. Derived, never stored independently. | `OrderLine.LineTotal` |
| **Order total** | ORD | Sum of the line totals. Derived. | `Order.Total` |
| **Order limit** | ORD | The maximum order total the store accepts. A business setting, configurable. | [`OrderLimits.MaxTotal`](../../src/Ordering.Domain/Orders/OrderLimits.cs) |
| **SKU** | All | *Stock Keeping Unit.* The business identifier of a sellable item, the **shared key** that lets Catalog, Ordering and Inventory refer to the same thing without sharing a model. | `Sku` (value object, one per context) |
| **Shipping address** | ORD | Where the order is to be delivered. A copy taken at submit time. | `ShippingAddress` (value object) |
| **Start** (an order) | ORD | The act of creating a new empty draft. | `Order.StartDraft(...)` |
| **Add line / Change quantity / Remove line** | ORD | Editing a draft. | `AddLine`, `ChangeLineQuantity`, `RemoveLine` |
| **Submit** | ORD | The customer commits to the order. Draft → Submitted. After this, lines are frozen and the store starts reserving stock. | `Order.Submit()`, `SubmitOrder` command, `OrderSubmitted` event |
| **Place** (an order) | ORD (UI wording only) | Customer-facing phrase for the click that commits to buying. **Not a separate operation:** it is exactly **Submit**. Allowed in button text and marketing copy; never in code. See the decision below. | none. Maps to `SubmitOrder` |
| **Confirm** | ORD | The store accepts the order because stock is reserved. Submitted → Confirmed. Done by the system when Inventory reports success. | `Order.Confirm()`, `OrderConfirmed` |
| **Ship** | ORD | The warehouse has dispatched the order. Confirmed → Shipped. Terminal. | `Order.Ship()`, `OrderShipped` |
| **Cancel** | ORD | The order is abandoned. Allowed from Draft, Submitted, or Confirmed; **never** after Shipped. Always has a reason. | `Order.Cancel(reason)`, `OrderCancelled`, `CancellationReason` |
| **Order status** | ORD | Where the order is in its life: Draft, Submitted, Confirmed, Shipped, Cancelled. | `OrderStatus` |
| **Reservation** | INV | A promise that specific stock is held for one order. Reduces what is *available*, not what is *on hand*. | `Reservation` (Inventory) |
| **On hand** | INV | Physical units in the warehouse. | `StockItem.OnHand` |
| **Available** | INV | On hand minus currently reserved. What can still be promised. | `StockItem.Available` |
| **Reserve / Release** | INV | Create a reservation for an order / give the held stock back. | `StockItem.Reserve(...)`, `Release(...)` |
| **Product** | CAT | A thing the store sells, with name, description, category and **current** price. | `Product` (Catalog aggregate) |
| **Current price** | CAT | What a product costs *now*. Changes over time. | `Product.Price` |

## Terms that mean different things in different contexts

These are the dangerous ones. Same word, different model. We keep them separate on purpose.

| Word | In Catalog | In Ordering | In Inventory | What we do about it |
|---|---|---|---|---|
| **Product** | A rich thing: name, description, category, images, **current** price. | Not a concept. Ordering only has *what was ordered*: SKU, name as shown, unit price snapshot. | Not a concept. Inventory only sees SKU and counts. | Ordering has no `Product` class. A line holds `ProductId`, `Sku`, `ProductName`, `UnitPrice`, a **snapshot** copied from Catalog when the line is added. |
| **Price** | The current selling price; changes. | The unit price **captured on the line**; never changes afterwards. | Not applicable. | Different names: `Product.Price` (CAT) vs `OrderLine.UnitPrice` (ORD). |
| **Customer** | May later mean accounts and profile (not modelled). Only a minimal loyalty tier is kept, for pricing. | Only an identity (`CustomerId`) attached to an order. | Not applicable. | The `Order` never loads a Customer; it stores the `CustomerId`. Ordering keeps a tiny `Customer` aggregate (name, loyalty tier) of its own, used only by pricing; see [domain-services-and-specifications.md](../03-domain-layer/domain-services-and-specifications.md). |
| **Order** | Not applicable. | The aggregate described above. | Only "which order a reservation is for": an `OrderId` reference. | Inventory stores `OrderId` as an opaque value and never sees order status, lines or prices. |
| **Quantity** | Not stocked here. | Units the customer wants. | Units on hand / reserved / available. | Same word, same unit, different meaning (demand vs supply). Two `Quantity` types in two contexts are intentional. |
| **Available** | Whether a product can be shown/sold (a flag). | Not used. | Units not yet reserved. | In Ordering we never say "available"; we say *reserved* after the fact. |
| **Cancelled / Released** | Not applicable. | Order is **Cancelled** (an order concept). | The reservation is **Released** (a stock concept). | One causes the other via an event, but the words are not interchangeable. |
| **Status** | Product lifecycle (active/discontinued). | Order status (Draft … Cancelled). | Reservation status. | Always qualify: `OrderStatus`, never bare `Status`. |

## Words we avoid, and why

| Avoid | Use | Why |
|---|---|---|
| *Place* (an order) in code | **Submit** | See decision below. "Place order" is allowed as button text in a UI. |
| *Create order* | **Start** (draft) | "Create" is a CRUD word; it hides that a draft is not yet a commitment. |
| *Update order* | the specific verb: **Add line**, **Change quantity**, **Submit**, **Cancel** | "Update" lets anything change. We only allow named business operations. |
| *Complete*, *Process*, *Finalize* | **Confirm** or **Ship** | Vague: each hides which of two different transitions is meant. |
| *Delete order* | **Cancel** | Orders are never deleted; they are cancelled and kept as history. |
| *Cart*, *Basket* | **Draft** | One concept, one name. A draft *is* the basket in this domain. |
| *Item* | **Line** (an order line) or **Product** (CAT) | "Item" is ambiguous between a line, a product, and a stock unit. |
| *Stock* for a reservation | **Reservation** | Stock is the supply; a reservation is a claim on it. |

## Decision: "Submit" in code, "Place" only in the UI

### Context
The business says "place an order" for the customer's commit click. The requirements also list *Place* and *Submit* as separate terms, and the state flow calls the first state after Draft *Submitted*.

### Decision
There is **one** transition, and its name is **Submit**. "Place" is a customer-facing synonym allowed in UI copy and marketing, and it maps to the `SubmitOrder` command. We never create a second method or state called Place.

### Why
Two words for one transition guarantees that someone eventually implements them as two different things. The state is called *Submitted* in the flow we agreed, so the verb that leads to it must be *Submit*.

### Alternatives considered
- **Place = start the draft, Submit = commit.** Plausible, but conflicts with the common meaning of "place an order" (which is the commit) and with *Start*, which we already use.
- **Use Place everywhere.** Would require renaming the state to *Placed*, contradicting the agreed flow.

### Trade-offs
Support staff and customers may say "place"; engineers must translate. The glossary is the translation table.

### Common mistakes
- Adding `Place` as an alias method "for convenience".
- Naming the API route or event `OrderPlaced` while the aggregate says `Submit`. Names must match across layers.
- Using *Confirm* for the customer's click. Confirm is the **store's** acceptance, after stock is reserved.

## Decision: separate vocabularies per context (no shared "Product")

### Context
Catalog, Ordering and Inventory all talk about "products" and "quantities", and the temptation is to share one class.

### Decision
Each context owns its own model of the same real-world thing. The only thing shared is the **SKU** string as an identifier, plus the published contracts described in [bounded-contexts-and-context-map.md](bounded-contexts-and-context-map.md).

### Why
A shared `Product` class couples three teams' reasons to change. Ordering needs a frozen snapshot, Catalog needs a living record, Inventory needs a counter.

### Alternatives considered
A shared "Domain.Common" project with `Product`, `Money`, and `Sku`. Rejected: it becomes a hidden shared kernel that every context must change in lockstep.

### Trade-offs
Some duplication (for example, a `Sku` type per context). We accept it; the duplication is tiny and the independence is the point.

### Common mistakes
- Putting `Product` in a "shared" project because "it's the same product".
- Using a Catalog entity inside an Order line, so a price edit changes old orders.
- Translating terms silently in code. If Ordering calls it `UnitPrice` and Catalog calls it `Price`, the mapping lives in one explicit place (the anti-corruption layer).

## Related documents

[Domain services and specifications](../03-domain-layer/domain-services-and-specifications.md) · [Bounded contexts and context map](bounded-contexts-and-context-map.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
