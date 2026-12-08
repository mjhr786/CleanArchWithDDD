# ADR-0023: A modular monolith with one database per bounded context

**Status:** Accepted · **Date:** 2026-12-08

**Code this governs:** [Ordering.Api Program.cs](../../src/Ordering.Api/Program.cs) (the composition root hosting both contexts), [InventoryServiceCollectionExtensions.cs](../../src/Ordering.Api/Composition/InventoryServiceCollectionExtensions.cs), [InventoryDbContext.cs](../../src/Inventory.Infrastructure/Persistence/InventoryDbContext.cs), [OrderingDbContext.cs](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs), [InventoryPersistenceOptions.cs](../../src/Inventory.Infrastructure/InventoryPersistenceOptions.cs), [ModularMonolithTests.cs](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs), [FlowFactory.cs](../../tests/Integration.Tests/Support/FlowFactory.cs). Teaching text: [bounded-context-integration.md](../07-integration/bounded-context-integration.md), [multi-database-on-sqlite.md](../07-integration/multi-database-on-sqlite.md), [modular-monolith-vs-microservices.md](../07-integration/modular-monolith-vs-microservices.md).

## Context

We want to teach bounded contexts and integration without the operating cost of several services, but also without a monolith whose parts can reach into each other.

## Decision

Ordering and Inventory are separate sets of projects (Domain, Application, Infrastructure) in **one deployable** hosted by `Ordering.Api`, the only project allowed to reference both. They share nothing but `Shared.Contracts` and `Shared.Messaging` ([ADR-0015](adr-0015-one-shared-contracts-project.md)). **Each owns its own SQLite database**, with its own outbox and inbox, no cross-context joins and no shared tables. Architecture tests enforce the references; tests use one open in-memory connection per context.

## Why

- Boundaries enforced by the compiler and by tests are real; boundaries by convention rot.
- Separate databases remove the easiest shortcut (a join), forcing the message-based design that will survive extraction.
- One process keeps debugging, deployment and tests simple.

## Alternatives considered

- **Microservices now.** Needs containers, a broker and per-service pipelines, none of which this environment allows; and it hides the lesson behind plumbing.
- **A single project with folders.** Cheapest; nothing stops a folder reaching into another.
- **One database, separate schemas.** A reasonable middle road for real systems, but too easy to join across, and SQLite has no schemas.

## Consequences

- Duplicated base types and plumbing per context ([bounded-context-integration.md](../07-integration/bounded-context-integration.md)).
- Eventual consistency and its complexity (saga, inbox, timeouts) from day one.
- The API composition root is the single, documented exception to the "no cross-references" rule.
- SQLite cannot demonstrate real concurrency or network failure.

## Common mistakes

- Pointing both contexts at one file "for now".
- Letting the composition root accumulate logic.
- Believing in-process delivery makes the messaging problems go away: our bus is deliberately asynchronous and lossy-tolerant.

## What would change in production

Follow the extraction checklist in [modular-monolith-vs-microservices.md](../07-integration/modular-monolith-vs-microservices.md) when a concrete pressure (scale, team autonomy, fault isolation) appears.

## Related documents

[Bounded-context integration: Ordering talks to Inventory](../07-integration/bounded-context-integration.md) · [Modular monolith versus microservices](../07-integration/modular-monolith-vs-microservices.md) · [One database per context, on SQLite](../07-integration/multi-database-on-sqlite.md) · [ADR-0015](adr-0015-one-shared-contracts-project.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
