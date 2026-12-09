# Bounded contexts and context map

> Terminology: **upstream** supplies something; **downstream** depends on it. See [ubiquitous-language.md](ubiquitous-language.md) for the terms that differ per context.
> Class names are the real ones; the stand-in Catalog is the only part still behind an interface with an in-memory adapter.

## The three contexts

| Context | Responsibility | Owns | Phase |
|---|---|---|---|
| **Ordering** | The lifecycle and rules of an order | `Order`, `OrderLine`, price snapshots | Modelled in depth first (core) |
| **Catalog** | What we sell and at what current price | `Product`, SKU, current price | Stand-in behind an interface first (supporting) |
| **Inventory** | How much stock exists and what is promised to orders | `StockItem`, `StockReservation` | **Now a real module** (`Inventory.*`, own database), integrated by messages: [07-integration](../07-integration/bounded-context-integration.md) |

Not contexts (generic, out of scope): identity, payments, tax, carriers, notifications. See [domain-overview.md](domain-overview.md).

Physical shape: **one deployable (modular monolith)**, one module per context. A bounded context is a **model boundary**, not a network boundary. The module boundaries are where microservices *could* be cut later.

## Context map

```mermaid
flowchart LR
  classDef ctx fill:#fff9c4,stroke:#8a7f00,color:#000
  classDef acl fill:#d9c2ff,stroke:#6b46c1,color:#000
  classDef generic fill:#eeeeee,stroke:#999999,color:#555,stroke-dasharray: 4 3

  subgraph CATALOG["Catalog (supporting)"]
    CAT["Product, SKU, current price"]:::ctx
    CATPL["Published language: ProductPricing contract"]:::ctx
  end

  subgraph ORDERING["Ordering (core)"]
    ACL1["ACL: CatalogPriceProvider + CatalogTranslator, translate the Catalog contract to a PriceQuote"]:::acl
    ORD["Order aggregate"]:::ctx
    ACL2["ACL: StockReservationIntegrationHandlers, translate Inventory events to saga steps"]:::acl
    ORDPL["Published language: OrderSubmitted, OrderCancelled"]:::ctx
  end

  subgraph INVENTORY["Inventory (supporting)"]
    ACL3["ACL: OrderIntegrationHandlers, translate Ordering events to ReserveStockForOrder and ReleaseStockForOrder"]:::acl
    INV["StockItem, Reservation"]:::ctx
    INVPL["Published language: StockReserved, StockReservationFailed"]:::ctx
  end

  PAY["Payments (generic, out of scope)"]:::generic
  IDN["Identity (generic, out of scope)"]:::generic

  CAT --> CATPL
  CATPL -->|"Customer-Supplier: Catalog upstream, Ordering downstream"| ACL1 --> ORD
  ORD --> ORDPL
  ORDPL -->|"Published Language, events: Ordering upstream, Inventory downstream"| ACL3 --> INV
  INV --> INVPL
  INVPL -->|"Published Language, events: Inventory upstream, Ordering downstream"| ACL2 --> ORD
  CAT -. "SKU: shared identifier only, no shared model" .- INV
  IDN -. "CustomerId only" .-> ORD
  ORD -. "future: payment step" .-> PAY
```

## Relationships in detail

| # | Upstream → Downstream | Pattern | What crosses the boundary | Why this pattern |
|---|---|---|---|---|
| R1 | **Catalog → Ordering** | **Customer-Supplier** with a **Published Language** on the Catalog side and an **Anti-Corruption Layer** in Ordering | A query contract: `ProductId`, `Sku`, `Name`, `UnitPrice` (amount + currency as primitives), `IsSellable` | Ordering *needs* prices and Catalog agrees to keep that contract stable (customer-supplier). Catalog's own model is much bigger (descriptions, categories, images). The ACL in Ordering copies only what an order line needs into a [PriceQuote](../../src/Ordering.Domain/Orders/PriceQuote.cs) (see [CatalogTranslator.cs](../../src/Ordering.Infrastructure/AntiCorruption/CatalogTranslator.cs)), so Catalog's growth never reaches the Order aggregate. |
| R2 | **Ordering → Inventory** | **Published Language** (integration events); Inventory has an **ACL** | `OrderSubmitted { OrderId, Lines[ Sku, Quantity ] }`, `OrderCancelled { OrderId }` | Ordering is the authority on *what the customer wants*. Inventory has no business reading an order; it needs only SKUs and quantities. Events keep the call asynchronous (eventual consistency). |
| R3 | **Inventory → Ordering** | **Published Language** (integration events); Ordering has an **ACL** | `StockReserved { OrderId, Lines[ Sku, Quantity ] }`, `StockReservationFailed { OrderId, Reason, Sku? }` | Inventory is the authority on stock. Ordering translates the answer into a command (`ConfirmOrder` or `CancelOrder`) via an adapter, so the Order aggregate never sees Inventory's vocabulary. |
| R4 | Catalog ↔ Inventory | **No direct relationship** | `Sku` as a shared **identifier** only | They only agree on what a SKU *is called*. Neither calls the other. |
| R5 | Identity → Ordering | Generic, **Conformist** | `CustomerId` | We take identity as-is from whatever identity provider is used. Not modelled. |

R2 and R3 together form a two-way collaboration, but each direction is its own one-way contract with its own upstream. That is what keeps the models separate.

## Contracts (published language)

| Contract | Owner | Fields (primitives only) | Consumers |
|---|---|---|---|
| Product pricing query | Catalog | `ProductId`, `Sku`, `Name`, `UnitPriceAmount`, `Currency`, `IsSellable` | Ordering (ACL: `PriceQuote`) |
| `OrderSubmitted` | Ordering | `OrderId`, `Lines[Sku, Quantity]`, `OccurredAt` | Inventory |
| `OrderCancelled` | Ordering | `OrderId`, `Reason`, `OccurredAt` | Inventory |
| `StockReserved` | Inventory | `OrderId`, `Lines[Sku, Quantity]`, plus the envelope | Ordering |
| `StockReservationFailed` | Inventory | `OrderId`, `Reason`, `Sku?`, plus the envelope | Ordering |

Contracts use **only primitives and simple records**, never the other context's domain types. Contract versions are additive-only in this project; a real system needs a versioning policy.

## How this maps onto the solution

- One module per context: Ordering first, then Inventory as a real second module; the Catalog is still only an in-process stand-in behind the same interface a real one would implement.
- The Application layer of Ordering defines the **ports** it needs (for example, a pricing lookup), shaped by Ordering's needs. Adapters implement them in Infrastructure. This is the ACL in code.
- Between contexts, events flow through a transactional outbox, an in-memory bus and an inbox (see [bounded-context-integration.md](../07-integration/bounded-context-integration.md)); a real system would swap the bus for a broker (hot spot H5 in [event-storming.md](event-storming.md)).
- Each context has its own database (own SQLite file, tables, outbox and inbox); no cross-context joins, no cross-context foreign keys ([multi-database-on-sqlite.md](../07-integration/multi-database-on-sqlite.md)).
- Dependency rule, enforced by [ModularMonolithTests.cs](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs): Ordering and Inventory never reference each other; only the contracts and messaging projects are shared.

## Decision: ACLs and published languages, no shared kernel

### Context
Three contexts need to cooperate on products, quantities and reservations. The quickest path is a shared project containing common types (`Money`, `Sku`, `Product`).

### Decision
No shared **domain** kernel: no `Money`, `Sku` or `Product` type is shared. Contexts communicate through **published contracts of primitives** ([Shared.Contracts](../../src/Shared.Contracts/IntegrationEvent.cs): immutable records, each carrying an `EventId`, `CorrelationId` and `OccurredOn` envelope) and each context translates them in its own **anti-corruption layer**. The only other shared project is a **technical** one, [Shared.Messaging](../../src/Shared.Messaging/IIntegrationEventBus.cs) (the bus abstraction), with no domain vocabulary ([ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md)). Technical plumbing such as the dispatcher is currently *copied* per context; see the [design review](../reviews/review-modular-monolith.md).

### Why
A shared kernel creates lockstep releases and tempts people to use another context's types in their domain. The ACL costs a mapping class and buys independence. Because Ordering is the core subdomain, it is the context we most want protected from others' changes.

### Alternatives considered
- **Shared kernel** (*Shared.Domain* with `Money`, `Sku`, `Product`). Less code now, high coupling later. Rejected.
- **Conformist Ordering** (use Catalog's model directly). Cheapest, but Ordering would inherit Catalog's changes and its concepts of "Product".
- **Open-host service with a rich REST API for each context.** Fine in separate deployables; unnecessary overhead inside one process.
- **Synchronous call from Ordering to Inventory.** Rejected for the reasons in [event-storming.md](event-storming.md).

### Trade-offs
- More small classes (adapters, snapshot types, contracts) and some deliberate duplication (a `Sku` per context).
- Eventual consistency: after submit, the order is not yet confirmed; UIs and tests must cope.
- A modular monolith lets us *see* the boundaries without running distributed infrastructure, but it also makes it easy to cheat (a direct reference). Hence the planned architecture test.

### Common mistakes
- Letting the ACL grow business rules. It translates; the aggregate decides.
- Passing the other context's entity or DTO type into the domain because "it already has all the fields".
- Cross-context foreign keys or joins "just for reporting".
- Treating shared identifiers (SKU) as permission to share models.
- Assuming a modular monolith is automatically well-separated; it only stays separated if the dependencies are tested.

## Related documents

[Bounded-context integration: Ordering talks to Inventory](../07-integration/bounded-context-integration.md) · [Event storming: Ordering (big picture)](event-storming.md) · [Ubiquitous language: Ordering](ubiquitous-language.md) · [Domain overview: Ordering](domain-overview.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
