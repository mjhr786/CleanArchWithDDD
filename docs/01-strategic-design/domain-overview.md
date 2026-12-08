# Domain overview: Ordering

> Part of [01-strategic-design](how-to-read-this-section.md). Names in `code font` are planned code names, not links yet.

## Business scenario

"CleanArch Store" is an online shop selling physical goods. A customer builds an order, commits to buying it, the store makes sure the goods are in stock, the warehouse ships them, and customer support steps in when something goes wrong.

The slice we model is **Ordering**: the lifecycle of an order from the moment a customer starts it until it is shipped or cancelled.

The happy path:

1. The customer **starts** an order (a *draft*) and **adds lines**. Each line records the product, quantity, and the price *at that moment*.
2. The customer provides a shipping address and **submits** the order. From here the order is frozen.
3. The store **reserves stock** for every line (this happens in Inventory, asynchronously).
4. When the reservation succeeds, the order is **confirmed**.
5. The warehouse picks and packs, then **ships** the order.

Unhappy paths:

- Stock cannot be reserved: the order is **cancelled** automatically with a reason.
- The customer (or support, on their behalf) **cancels** any time *before it ships*. If stock was reserved, it is released.
- Rules rejected at the keyboard: empty orders, zero quantities, mixed currencies, orders over the limit.

## Actors

| Actor | Who they are | What they do in Ordering | What they cannot do |
|---|---|---|---|
| **Customer** | A shopper | Start a draft, add / change / remove lines, set the shipping address, submit, cancel their own order before it ships, view their orders | Change a submitted order; ship; see other customers' orders |
| **Warehouse** | Fulfilment staff | See confirmed orders to pack, mark an order as shipped | Edit lines; cancel; ship an order that is not confirmed |
| **Support agent** | Customer service staff | View any order and its timeline, cancel on the customer's behalf (before shipping) | Edit lines of a submitted order; ship |
| **System** (policies) | Automated reactions to events | Request stock reservation, confirm the order on success, cancel on failure, release stock on cancellation | n/a |

Decision recorded here: **support agents cannot edit a submitted order's lines**. They cancel and the customer re-orders. This keeps the "only editable in Draft" rule absolute (INV-ORD-05 in [aggregates-and-invariants.md](aggregates-and-invariants.md)).

## Subdomain classification

| Subdomain | Type | Reasoning |
|---|---|---|
| **Ordering** (order lifecycle, price snapshot, order rules) | **Core** | This is where the store's rules live and where it differs from a competitor: what can be ordered, limits, when an order is committed. It changes with the business and deserves the most careful modelling and the most tests. *Assumption:* for a real shop, pricing/promotions might be the true differentiator. We declare Ordering core because it is the subject of this teaching project. |
| **Inventory** (stock levels, reservations) | **Supporting** | Necessary and specific to our business (how we reserve), but not a competitive edge. Custom-built because off-the-shelf tools do not match our reservation flow, yet it does not need the same modelling investment as Ordering. |
| **Catalog** (products, SKUs, current prices) | **Supporting** | Needed to sell anything. Mostly maintenance of product data. Becomes core only if we compete on curation or pricing strategy. |
| **Identity / authentication** | **Generic** | Solved problem. Buy or use a standard library. Ordering only holds a `CustomerId`. |
| **Payments** | **Generic** (out of scope) | Provided by a payment provider. See Out of scope below. |
| **Shipping carrier integration, tax calculation, notifications (email/SMS)** | **Generic** (out of scope) | Commodity capabilities, integrated rather than modelled. |

How the classification drives decisions:

- **Core** gets the full tactical toolkit: rich aggregates, value objects, domain events, exhaustive domain tests.
- **Supporting** gets simpler models. Inventory and Catalog will be thin, behind interfaces owned by Ordering's needs, until a phase says otherwise.
- **Generic** is never modelled by us.

## Scope for the first phases

| In scope | Out of scope (production would need these) |
|---|---|
| Order lifecycle Draft → Submitted → Confirmed → Shipped, and Cancel before Shipped | Payment authorization / capture, refunds |
| Price snapshot per line | Taxes, discounts, promotions, shipping fees |
| One currency per order, order total limit | Currency conversion |
| Eventual-consistency handshake with Inventory | Returns and exchanges, partial shipments, backorders |
| Customer, Warehouse, Support roles | Real authentication and authorization (we model the actor, not the login) |

## Business rules at a glance

Defined precisely, with IDs, in [aggregates-and-invariants.md](aggregates-and-invariants.md).

- A submitted order has at least one line; every quantity is greater than zero.
- All lines of an order share one currency.
- The order total cannot exceed a configurable limit.
- An order can be modified only while in Draft.
- State flow: Draft → Submitted → Confirmed → Shipped. Cancel is allowed only before Shipped.
- The price on a line is a snapshot taken when the line is added.
- Stock is reserved in Inventory after submission, with eventual consistency.

## Decision: where we start and how we classify

### Context
We are building a learning project, phase by phase, with three bounded contexts planned: Ordering, Catalog, Inventory (see [CLAUDE.md](../../CLAUDE.md)). We must decide where to invest modelling effort first.

### Decision
Ordering is the **core** subdomain and is modelled in depth. Catalog and Inventory are **supporting** and are represented in the first phases by narrow interfaces and simple stand-ins. Payments, identity, tax and carriers are **generic** and out of scope.

### Why
Classification tells us where rich domain modelling pays off. Ordering has the invariants, the state machine and the cross-context choreography. That is exactly where DDD earns its cost, and where a learner learns the most.

### Alternatives considered
- **Model all three contexts equally from day one.** Triples the early work, and the supporting contexts do not have enough rules to justify it.
- **One big "Shop" model.** Fastest to start, but "Product" and "Stock" would collide with "Order" language (see [ubiquitous-language.md](ubiquitous-language.md)) and the boundaries we want to teach would not exist.
- **Treat Catalog as core.** Valid for a real shop; rejected here because pricing strategy is not our teaching subject.

### Trade-offs
- Stand-ins for Catalog and Inventory mean some behaviour is simulated early. The seams (ports) are real, but the adapters are simplified.
- Declaring support agents unable to edit submitted orders is a business decision we made for simplicity. A real business might demand "amend order", which would be a new, deliberate design.

### Common mistakes
- Giving every subdomain the same level of modelling effort.
- Modelling a generic subdomain (payments, identity) ourselves because it feels more "complete".
- Letting the supporting contexts' data structures leak into Ordering's model because "it is already there".

## Related documents

[Aggregates and invariants](aggregates-and-invariants.md) · [How to read this section (for N-tier / CRUD developers)](how-to-read-this-section.md) · [Ubiquitous language: Ordering](ubiquitous-language.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
