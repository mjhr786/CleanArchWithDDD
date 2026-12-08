# ADR-0015: One `Shared.Contracts` project (not one per context)

**Status:** Accepted.

Related: [Shared.Contracts](../../src/Shared.Contracts/IntegrationEvent.cs), [OrderSubmittedIntegrationEvent.cs](../../src/Shared.Contracts/Ordering/OrderSubmittedIntegrationEvent.cs), [StockReservedIntegrationEvent.cs](../../src/Shared.Contracts/Inventory/StockReservedIntegrationEvent.cs), [Shared.Messaging](../../src/Shared.Messaging/IIntegrationEventBus.cs), [ModularMonolithTests.cs](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs), [bounded-context-integration.md](../07-integration/bounded-context-integration.md).

## Context

Ordering and Inventory must exchange messages without referencing each other. The messages have to live somewhere both can see. Options: one shared project, or one contracts project per publishing context (*Ordering.Contracts*, *Inventory.Contracts*).

## Decision

One project, **`Shared.Contracts`**, with zero dependencies, holding only immutable `record`s and enums, in a folder per **publisher** (`Ordering/`, `Inventory/`). The envelope (`EventId`, `CorrelationId`, `OccurredOn`) is a record base class, `IntegrationEvent`, in the same project. The in-memory bus lives in a second project, **`Shared.Messaging`**, which references only Contracts.

## Why

- Four message types and one envelope do not justify four assemblies; one project has the least ceremony to read and to reference.
- A single "published language" folder makes the whole inter-context conversation readable in one place ([bounded-context-integration.md](../07-integration/bounded-context-integration.md)).
- The rules that matter hold either way and are enforced by tests: no project references, only records/enums, no domain types, never used from a Domain.

## Alternatives considered

- **Per-context contracts projects.** Clearer ownership (only the publisher changes its contract; consumers reference a package version). It is what you want when the contexts are owned by different teams and versioned independently. Rejected here as ceremony for a one-team repo; the folder-per-publisher convention keeps the door open, and moving a folder to its own project is a mechanical change.
- **Consumers define their own copy of what they need (consumer-driven contracts).** Most decoupled; needs serializer-compatible duplication and contract tests between copies. Mentioned as the next step in [modular-monolith-vs-microservices.md](../07-integration/modular-monolith-vs-microservices.md).
- **Reference the other context's Domain or Application.** Exactly what we are avoiding.

## Trade-offs

- A change to a contract compiles against every consumer at once: good for safety in a monolith, a coordination point in a distributed system. Hence versioned type names in the outbox registry (`StockReserved.v1`).
- One project means any context *could* reference another context's messages that it has no business reading. Conventions (folder per publisher) and review, not the compiler, prevent that.
- The base record is the one piece of shared inheritance; it carries data only, no behaviour.

## Common mistakes

- Putting a helper (a static factory, a validation method) in Contracts: it becomes shared behaviour and a dependency magnet. The architecture test rejects non-record types.
- Putting a domain type (`Sku`, `Money`) in a message. Messages carry primitives (`string`, `int`, `decimal`, `Guid`); each side validates into its own types.
- Renaming or removing a field of a published event. Add fields (optional), publish a `v2`, keep reading `v1` until the outbox is drained.

## What would change in production

Messages would be serialised in a schema format (JSON Schema/Avro/Protobuf) with compatibility checks in CI, and contracts would ship as versioned packages.

## Exercise for the reader

Split `Shared.Contracts` into *Ordering.Contracts* and *Inventory.Contracts*. Which projects change their references, and which architecture-test rule has to be rewritten?

## Related documents

[Bounded-context integration: Ordering talks to Inventory](../07-integration/bounded-context-integration.md) · [Modular monolith versus microservices](../07-integration/modular-monolith-vs-microservices.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
