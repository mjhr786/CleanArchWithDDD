# Event storming: Ordering (big picture)

> A text/Mermaid version of a big-picture event storm. Vocabulary comes from [ubiquitous-language.md](ubiquitous-language.md); the aggregates named here are specified in [aggregates-and-invariants.md](aggregates-and-invariants.md).
> Names in `code font` are planned code names.

## Legend

| Sticky | Meaning | Naming rule |
|---|---|---|
| Actor | A person (or system) who triggers a command | Noun |
| Command | An intent to do something; **can be rejected** | Imperative: `SubmitOrder` |
| Domain event | A fact that **already happened**; cannot be rejected | Past tense: `OrderSubmitted` |
| Policy | A reaction: "whenever event X, then command Y" | "When ... then ..." |
| Aggregate | The thing that decides whether a command succeeds | Noun |
| Read model | Data shaped for someone to look at; no rules | `...Summary`, `...List` |

## Big picture timeline

```mermaid
flowchart LR
  classDef actor fill:#fff3b0,stroke:#b59b00,color:#000
  classDef command fill:#a8d0ff,stroke:#2b6cb0,color:#000
  classDef event fill:#ffcf99,stroke:#c05621,color:#000
  classDef policy fill:#d9c2ff,stroke:#6b46c1,color:#000
  classDef aggregate fill:#fff9c4,stroke:#8a7f00,color:#000
  classDef readmodel fill:#b7f0c1,stroke:#2f855a,color:#000

  CUS(["Customer"]):::actor
  WH(["Warehouse"]):::actor
  SUP(["Support agent"]):::actor

  subgraph ORDERING["Ordering context"]
    cStart["Start / edit draft: StartOrder, AddOrderLine, ChangeLineQuantity, RemoveOrderLine, SetShippingAddress"]:::command
    eDraft["OrderDraftStarted, OrderLineAdded, OrderLineQuantityChanged, OrderLineRemoved, ShippingAddressSet"]:::event
    cSubmit["SubmitOrder"]:::command
    eSubmitted["OrderSubmitted"]:::event
    cConfirm["ConfirmOrder"]:::command
    eConfirmed["OrderConfirmed"]:::event
    cShip["ShipOrder"]:::command
    eShipped["OrderShipped"]:::event
    cCancel["CancelOrder"]:::command
    eCancelled["OrderCancelled"]:::event
    ORD{{"Order aggregate"}}:::aggregate
    pConfirm{{"Policy: when StockReserved then ConfirmOrder"}}:::policy
    pFail{{"Policy: when StockReservationFailed then CancelOrder with reason OutOfStock"}}:::policy
    rmList[("Read model: MyOrders, OrderDetails")]:::readmodel
    rmPick[("Read model: WarehousePickList")]:::readmodel
    rmTimeline[("Read model: OrderTimeline for support")]:::readmodel
  end

  subgraph INVENTORY["Inventory context"]
    pReserve{{"Policy: when OrderSubmitted then ReserveStock"}}:::policy
    cReserve["ReserveStock"]:::command
    STK{{"StockItem aggregate (outline)"}}:::aggregate
    eReserved["StockReserved"]:::event
    eFailed["StockReservationFailed"]:::event
    pRelease{{"Policy: when OrderCancelled then ReleaseReservation"}}:::policy
    cRelease["ReleaseReservation"]:::command
    eReleased["ReservationReleased"]:::event
  end

  CUS --> cStart --> ORD --> eDraft
  CUS --> cSubmit --> ORD --> eSubmitted
  eSubmitted --> pReserve --> cReserve --> STK
  STK --> eReserved
  STK --> eFailed
  eReserved --> pConfirm --> cConfirm --> ORD --> eConfirmed
  eFailed --> pFail --> cCancel
  WH --> cShip --> ORD --> eShipped
  CUS --> cCancel
  SUP --> cCancel
  cCancel --> ORD --> eCancelled
  eCancelled --> pRelease --> cRelease --> STK --> eReleased
  eDraft --> rmList
  eSubmitted --> rmList
  eConfirmed --> rmList
  eConfirmed --> rmPick
  eShipped --> rmList
  eShipped --> rmPick
  eCancelled --> rmList
  eCancelled --> rmPick
  eDraft --> rmTimeline
  eSubmitted --> rmTimeline
  eConfirmed --> rmTimeline
  eShipped --> rmTimeline
  eCancelled --> rmTimeline
```

How to read it: left to right is roughly time. A command goes into an aggregate; the aggregate either rejects it or emits an event; policies turn events into new commands, possibly in another context.

## Domain events

Events are facts, past tense, named in the language of [ubiquitous-language.md](ubiquitous-language.md).

| Event | Context | Raised by (aggregate) | Triggered by command | Notes |
|---|---|---|---|---|
| `OrderDraftStarted` | Ordering | Order | `StartOrder` | Carries `OrderId`, `CustomerId`. |
| `OrderLineAdded` | Ordering | Order | `AddOrderLine` | Carries the **price snapshot**. |
| `OrderLineQuantityChanged` | Ordering | Order | `ChangeLineQuantity` | Draft only. |
| `OrderLineRemoved` | Ordering | Order | `RemoveOrderLine` | Draft only. |
| `ShippingAddressSet` | Ordering | Order | `SetShippingAddress` | Draft only. |
| `OrderSubmitted` | Ordering | Order | `SubmitOrder` | **Integration-relevant:** starts stock reservation. Carries lines (SKU, quantity). |
| `OrderConfirmed` | Ordering | Order | `ConfirmOrder` | Stock is secured. |
| `OrderShipped` | Ordering | Order | `ShipOrder` | Terminal. |
| `OrderCancelled` | Ordering | Order | `CancelOrder` | **Integration-relevant:** Inventory releases any reservation. Carries reason. |
| `StockReserved` | Inventory | StockItem (outline) | `ReserveStock` | Published back to Ordering. |
| `StockReservationFailed` | Inventory | StockItem (outline) | `ReserveStock` | Carries the SKUs that could not be reserved. |
| `ReservationReleased` | Inventory | StockItem (outline) | `ReleaseReservation` | Informational. |
| `ProductPriceChanged` | Catalog | Product (outline) | (Catalog admin) | **Deliberately not consumed by Ordering.** Unit prices are snapshots, so existing orders never react to it. |

Domain events vs integration events: an *integration event* is a domain event that has been translated into a **published contract** for another context (see [bounded-contexts-and-context-map.md](bounded-contexts-and-context-map.md)). Inside Ordering the event may carry rich types. On the boundary it carries primitives.

## Commands and who issues them

| Command | Issued by | Target aggregate | Rejected when |
|---|---|---|---|
| `StartOrder` | Customer | Order (new) | n/a |
| `AddOrderLine` | Customer | Order | not Draft; quantity ≤ 0; currency mismatch; duplicate SKU; total would exceed limit |
| `ChangeLineQuantity` | Customer | Order | not Draft; quantity ≤ 0; total would exceed limit; line not found |
| `RemoveOrderLine` | Customer | Order | not Draft; line not found |
| `SetShippingAddress` | Customer | Order | not Draft; address incomplete |
| `SubmitOrder` | Customer | Order | not Draft; no lines; no shipping address; total over limit |
| `ConfirmOrder` | **System** (policy) | Order | not Submitted |
| `ShipOrder` | Warehouse | Order | not Confirmed |
| `CancelOrder` | Customer, Support agent, or System (policy) | Order | already Shipped or already Cancelled; reason missing |
| `ReserveStock` | System (policy) | StockItem (Inventory) | n/a: failure is expressed as an *event*, not a rejection |
| `ReleaseReservation` | System (policy) | StockItem (Inventory) | none: must be idempotent |

## Policies (reactions)

| # | When | Then | Where it lives | Notes |
|---|---|---|---|---|
| P1 | `OrderSubmitted` | `ReserveStock` | Inventory side of the boundary | Asynchronous: eventual consistency. |
| P2 | `StockReserved` | `ConfirmOrder` | Ordering | If the order was meanwhile cancelled, ignore the event (the command is rejected, which is correct). Inventory's P4 will release the stock. |
| P3 | `StockReservationFailed` | `CancelOrder` (reason: *OutOfStock*) | Ordering | System-initiated cancellation. If the order is already Cancelled (customer cancelled first, see H1), the command is rejected and the handler treats that as a no-op, not an error. |
| P4 | `OrderCancelled` | `ReleaseReservation` | Inventory side of the boundary | Must be safe if there is nothing to release (cancelled before reserving). |

## Read models

| Read model | Audience | Fed by events | Content |
|---|---|---|---|
| `MyOrders`, `OrderDetails` | Customer | all Ordering events | Status, lines, total, shipping address |
| `WarehousePickList` | Warehouse | `OrderConfirmed` (add), `OrderShipped` and `OrderCancelled` (remove) | Orders to pack: lines and address only |
| `OrderTimeline` | Support agent | all Ordering events | Chronological history including cancellation reasons |

Read models contain **no business rules**. They may be queried straight from the database without loading aggregates (decided in [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md)).

## Aggregates the stickies point to

| Aggregate | Context | Detail |
|---|---|---|
| **Order** (root) with OrderLine | Ordering | Modelled in full: [aggregates-and-invariants.md](aggregates-and-invariants.md) |
| **StockItem** (outline) | Inventory | Outline only; a design question is open, see Hot spots |
| **Product** (outline) | Catalog | Outline only |

## Hot spots (open questions)

| # | Question | Why it matters | Current stance |
|---|---|---|---|
| H1 | **Cancel races with reservation.** The customer cancels while Inventory is reserving. | `StockReserved` can arrive after `OrderCancelled`. | Ordering rejects `ConfirmOrder` on a Cancelled order; Inventory releases on `OrderCancelled`. Both handlers must be **idempotent**. Tested explicitly. |
| H2 | **Partial reservation.** Three lines, two in stock. | Reserving per SKU cannot be atomic across several StockItems. | Treat "all or nothing": on any failure, release what was reserved and publish one `StockReservationFailed`. Mechanism decided in the Inventory phase. |
| H3 | **Reservation never answers.** Inventory is down. | Orders could stay Submitted forever. | Not modelled in the first phases. Production needs a timeout policy (for example, auto-cancel after N minutes). |
| H4 | **Payment.** When is the customer charged? | Real orders are confirmed on payment *and* stock. | Out of scope. Production would add a payment step between Submit and Confirm. |
| H5 | **Delivery of events.** What if the process crashes between saving the order and publishing `OrderSubmitted`? | Lost events leave orders stuck in Submitted. | **Resolved:** a transactional outbox writes the integration event in the same transaction as the order, and a poller delivers it ([outbox-pattern.md](../05-infrastructure/outbox-pattern.md)). |
| H6 | **Who may cancel what.** Authorization. | Customers must only cancel their own orders. | Authorization is out of scope; the actor is modelled, the login is not. |

## Decision: choreography with policies instead of one orchestrator

### Context
Submitting an order triggers work in a second context (Inventory) and has a conditional outcome (confirm or cancel).

### Decision
Model the interaction as **event choreography**: Ordering raises `OrderSubmitted`, Inventory reacts and answers with `StockReserved` or `StockReservationFailed`, and Ordering reacts to that. There is no central "OrderProcess" object coordinating both.

### Why
It keeps each context's rules in that context, makes the contracts explicit (events), and matches the eventual-consistency requirement. With only two contexts and four policies, an orchestrator would add machinery without removing complexity.

### Alternatives considered
- **Synchronous call to Inventory inside `SubmitOrder`.** Simpler to follow, but couples availability and transactions across contexts and contradicts the "eventual consistency" rule.
- **A saga / process manager.** The right answer when payment, shipping and multi-step compensation join in. Overkill for now; called out as the production upgrade path.

### Trade-offs
Reading the flow means following events across modules. The diagram above exists to compensate. The system is briefly in an in-between state (Submitted) which UIs and tests must handle.

### Common mistakes
- Naming events as commands (`ConfirmOrder` vs `OrderConfirmed`), which mixes intent and fact.
- Putting logic in the policy handler that belongs in the aggregate (the handler should translate and call, not decide).
- Forgetting idempotency: events can be delivered twice.
- Letting a read model enforce a rule.

## Related documents

[Ubiquitous language: Ordering](ubiquitous-language.md) · [Aggregates and invariants](aggregates-and-invariants.md) · [Bounded contexts and context map](bounded-contexts-and-context-map.md) · [ADR-0008](../08-decision-records/adr-0008-reads-bypass-the-aggregate.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
