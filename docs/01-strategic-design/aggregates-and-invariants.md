# Aggregates and invariants

> An **aggregate** is a cluster of objects treated as one unit for changes, with one **root** that guards the rules (**invariants**). All invariants below are written *before* the code; each becomes at least one unit test.
> Terms: [ubiquitous-language.md](ubiquitous-language.md). Flow of events: [event-storming.md](event-storming.md). Context boundaries: [bounded-contexts-and-context-map.md](bounded-contexts-and-context-map.md).
> Names in `code font` are planned code names, not links.

## Aggregate: Order (Ordering context)

- **Root:** `Order` (identified by `OrderId`)
- **Entities inside:** `OrderLine` (identified by `OrderLineId`, local to the order)
- **Value objects:** `OrderId`, `OrderLineId`, `CustomerId`, `Sku`, `ProductId`, `Quantity`, `Money`, `Currency`, `ShippingAddress`, `CancellationReason`, `OrderStatus`

```mermaid
classDiagram
  class Order {
    <<Aggregate Root>>
    OrderId Id
    CustomerId CustomerId
    OrderStatus Status
    Currency Currency
    ShippingAddress ShippingAddress
    Money Total
    StartDraft()
    AddLine()
    ChangeLineQuantity()
    RemoveLine()
    SetShippingAddress()
    Submit()
    Confirm()
    Ship()
    Cancel()
  }
  class OrderLine {
    <<Entity>>
    OrderLineId Id
    ProductId ProductId
    Sku Sku
    string ProductName
    Money UnitPrice
    Quantity Quantity
    Money LineTotal
  }
  class Money {
    <<Value Object>>
    decimal Amount
    Currency Currency
  }
  class Quantity {
    <<Value Object>>
    int Value
  }
  class ShippingAddress {
    <<Value Object>>
  }
  Order "1" *-- "0..*" OrderLine : lines
  Order *-- ShippingAddress
  OrderLine *-- Money : unit price snapshot
  OrderLine *-- Quantity
  Order ..> CustomerId : reference by ID
  OrderLine ..> ProductId : reference by ID plus snapshot
```

### State machine

```mermaid
stateDiagram-v2
  [*] --> Draft: StartDraft
  Draft --> Submitted: Submit
  Submitted --> Confirmed: Confirm
  Confirmed --> Shipped: Ship
  Draft --> Cancelled: Cancel
  Submitted --> Cancelled: Cancel
  Confirmed --> Cancelled: Cancel
  Shipped --> [*]
  Cancelled --> [*]
```

| From | Allowed transitions | Anything else |
|---|---|---|
| Draft | Submit, Cancel | Confirm, Ship rejected |
| Submitted | Confirm, Cancel | Submit, Ship rejected |
| Confirmed | Ship, Cancel | Submit, Confirm rejected |
| Shipped | none (terminal) | everything rejected, **including Cancel** |
| Cancelled | none (terminal) | everything rejected |

### Invariants

Each invariant is "always true after any operation completes". "Checked in" names the planned method that enforces it.

| ID | Invariant | Checked in | Violation |
|---|---|---|---|
| **INV-ORD-01** | A **submitted** order (Submitted, Confirmed, Shipped) has **at least one line**. A Draft may be empty (it is a work in progress). | `Submit` | Domain error: `EmptyOrder` |
| **INV-ORD-02** | Every line's quantity is **greater than zero**. | `AddLine`, `ChangeLineQuantity` (and `Quantity` construction) | `InvalidQuantity` |
| **INV-ORD-03** | **All lines share one currency**, and it equals the order's currency. The order's currency is fixed by its first line and is released again if the draft becomes empty. | `AddLine` | `CurrencyMismatch` |
| **INV-ORD-04** | The **order total never exceeds the configured limit.** Checked on every change that can raise the total, and again on `Submit` (the limit may have been lowered after lines were added). | `AddLine`, `ChangeLineQuantity`, `Submit` | `OrderLimitExceeded` |
| **INV-ORD-05** | Lines and shipping address can be **changed only in Draft**. | `AddLine`, `ChangeLineQuantity`, `RemoveLine`, `SetShippingAddress` | `OrderNotEditable` |
| **INV-ORD-06** | Status changes follow **only** the transitions in the table above. There is no public way to set the status directly. | `Submit`, `Confirm`, `Ship`, `Cancel` | `InvalidStateTransition` |
| **INV-ORD-07** | **Cancel is allowed only before Shipped.** Cancelling requires a non-empty reason. | `Cancel` | `OrderAlreadyShipped`, `CancellationReasonRequired` |
| **INV-ORD-08** | A line's **unit price is a snapshot**: set once when the line is added, never recalculated or changed. To change price, remove the line and add it again (a deliberate act that takes a new snapshot). | `OrderLine` has no setter; `AddLine` | n/a (no way to express a violation) |
| **INV-ORD-09** | **One line per SKU.** Adding a SKU already on the order is rejected; use `ChangeLineQuantity`. | `AddLine` | `DuplicateSku` |
| **INV-ORD-10** | **Submit needs a shipping address.** | `Submit` | `ShippingAddressRequired` |
| **INV-ORD-11** | **Totals are derived** from lines (`LineTotal = UnitPrice × Quantity`, `Total = Σ LineTotal`) and never stored independently, so they cannot disagree. | `OrderLine.LineTotal`, `Order.Total` | n/a |
| **INV-ORD-12** | **Identity is fixed:** `OrderId` and `CustomerId` never change after creation. | constructor, no setters | n/a |
| **INV-ORD-13** | **Ship requires Confirmed; Confirm requires Submitted.** A draft can never be shipped, and an order can never skip Submitted. (The aggregate does not know about stock. That an order is confirmed *only after* a reservation succeeded is guaranteed by policy P2 in [event-storming.md](event-storming.md), the only caller of `Confirm`, not by this invariant.) | `Ship`, `Confirm` | `InvalidStateTransition` |

Notes on the rules:

- **Order limit is configuration, but the Domain does not read configuration.** The Application layer supplies the limit to the aggregate (mechanism: passed as an `OrderLimits` argument, see [ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md)). The *rule* lives in the aggregate; the *value* comes from outside.
- **Empty drafts are legal** (INV-ORD-01). Rejecting empty drafts would make "start, then add the first line" impossible. The rule bites at `Submit` and never lets a submitted order lose its lines, because lines are frozen (INV-ORD-05).
- **Duplicate SKUs are rejected** (INV-ORD-09) rather than merged, because merging two lines with different price snapshots would silently break INV-ORD-08.
- **Cancelling a Confirmed order** is allowed; the `OrderCancelled` event makes Inventory release the stock (policy P4 in [event-storming.md](event-storming.md)).

### What is deliberately NOT inside the Order aggregate

| Not inside | Referenced how | Why not inside |
|---|---|---|
| **Customer** (name, email, address book, loyalty) | `CustomerId` only | Ordering needs only *who*. The customer changes independently and is not part of order consistency. Loading it would also couple Ordering to identity. |
| **Product** (description, category, images, current price) | `ProductId` and `Sku` plus a **snapshot** (name, unit price) copied onto the line | Catalog changes independently. A live reference would break INV-ORD-08. |
| **Stock / Reservation** | Not referenced by the Order at all. Correlated by `OrderId` on the Inventory side | Inventory owns stock invariants. The Order learns the outcome via events. |
| **Shipment / carrier / tracking** | Not modelled; `Ship` only records that the order is shipped | Carrier details are generic and will live in their own context if ever needed. |
| **Payment** | Not modelled | Out of scope; see H4 in [event-storming.md](event-storming.md). |
| **Order history / audit trail** | Read model `OrderTimeline`, built from events | History is for reading. Keeping it inside the aggregate would make it grow unbounded and slow every command. |
| **Customer's other orders** | Never | Different aggregates; "customer has at most N open orders" would be a *separate* policy, not an Order invariant. |

Rule of thumb applied: **if two things do not have to be consistent in the same instant, they are not in the same aggregate.**

### Transaction boundary

- **One command changes one `Order` in one database transaction.** No command modifies two aggregates.
- Everything inside the aggregate (the Order and all its lines) is saved together or not at all.
- Effects on other contexts are **never** part of this transaction. They happen later via events (`OrderSubmitted`, `OrderCancelled`) and are *eventually consistent*.
- **Concurrency:** two simultaneous commands on the same order must not both succeed blindly. We use **optimistic concurrency** with a version/concurrency token on the root. On SQLite the token has to be application-managed; production would use the database's native mechanism. See [ADR-0001](../08-decision-records/adr-0001-sqlite-instead-of-postgres.md).
- **Size:** an order's line count is small and bounded in practice, so loading the whole aggregate on each command is cheap. A real system would also cap the number of lines.

### Tests these invariants imply (written in the Domain phase)

Each INV-ORD-nn gets at least one *positive* test (rule holds) and one *negative* test (violation rejected). Tests are named after the rule, for example `INV_ORD_03_adding_a_line_in_another_currency_is_rejected` (see [the invariant tests](../../tests/Ordering.Domain.UnitTests/Orders/Invariants/Invariants_01_to_05.cs)). The state table above is tested exhaustively: every (state × operation) pair.

## Aggregate: StockItem (Inventory context): outline only

Not modelled until the Inventory phase. Recorded now so the Ordering design does not fight it.

- **Root:** `StockItem`, one per SKU. **Entities:** `Reservation` (keyed by `OrderId`). **Value objects:** `Sku`, `Quantity`.
- **Candidate invariants:** `INV-INV-01` available = on hand − reserved, and never negative; `INV-INV-02` at most one reservation per (SKU, OrderId), which makes `ReserveStock` idempotent; `INV-INV-03` releasing a reservation that does not exist is a no-op.
- **Open design question (hot spot H2):** one order spans several SKUs, therefore several `StockItem`s, therefore several transactions. "All or nothing" across SKUs needs a compensation step (release what was reserved). This is a *process*, not an invariant of one aggregate. Decided in the Inventory phase with its own ADR.
- Never contains: order lines, prices, order status. It knows only `OrderId`.

## Aggregate: Product (Catalog context): outline only

- **Root:** `Product` (`ProductId`). **Value objects:** `Sku`, `Money`, name.
- **Candidate invariants:** `INV-CAT-01` price is not negative; `INV-CAT-02` a non-sellable product cannot be offered for new lines.
- **SKU uniqueness** is *not* an aggregate invariant (it spans all products). It is enforced by a unique index at the persistence boundary, with a friendly domain error on conflict.
- Never contains: stock levels, anything about orders.

## Decision: a single small Order aggregate, everything else by ID

### Context
Orders involve customers, products, stock, shipments and payments. We must decide how much to pull into the Order's consistency boundary.

### Decision
`Order` owns only what must be consistent *at the same instant*: its lines, their snapshots, the currency, the total, the shipping address and the status. All other concepts are referenced by ID or reached through events.

### Why
The invariants we listed (INV-ORD-01 … 13) involve only data inside the order. Smaller aggregates mean smaller transactions, fewer concurrency conflicts and clear context boundaries. Eventual consistency with Inventory is a stated business rule, not a compromise.

### Alternatives considered
- **A large "Order" including customer, product and stock objects.** Matches the old table-and-join mindset, but loading and locking everything for each change creates contention and couples contexts.
- **`OrderLine` as its own aggregate.** The rules *across* lines (one currency, total limit, one line per SKU, Draft-only) need lines to be consistent with each other, so they belong together.
- **Merge duplicate SKUs into one line.** Convenient, but conflicts with the price snapshot rule (INV-ORD-08).
- **Allow empty submitted orders.** Defeats the purpose of Submit.

### Trade-offs
- Showing an order with product names, prices and customer name means the *line itself* must carry the snapshot (name, price), which is some duplication, or a read model must join. We copy what the order needs and leave the rest to read models.
- Any rule spanning orders (for example, "max 3 open orders per customer") cannot be an invariant here; it becomes a separate check with its own consistency story.
- Eventual consistency with Inventory means an order can be cancelled by the system after the customer saw "Submitted".

### Common mistakes
- Exposing a public setter on `Status` or `Quantity`, so the rules are bypassable.
- Holding `Product` or `Customer` object references inside `Order`.
- Recalculating a line's price from the live catalog "to be safe".
- Using a transaction to change an Order **and** an Inventory record together.
- Putting rules in an application service instead of the aggregate (the aggregate then becomes a bag of data again).
- Making the aggregate bigger "in case a rule needs it later". Add data to an aggregate only when an invariant requires it.
- Treating Catalog's or Inventory's outlines here as design decisions. They are placeholders until their own phases.

## Related documents

[Event storming: Ordering (big picture)](event-storming.md) · [Ubiquitous language: Ordering](ubiquitous-language.md) · [Bounded contexts and context map](bounded-contexts-and-context-map.md) · [ADR-0004](../08-decision-records/adr-0004-outside-values-enter-as-arguments.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
