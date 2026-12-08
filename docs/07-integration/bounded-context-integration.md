# Bounded-context integration: Ordering talks to Inventory

Two bounded contexts, one process. This document explains the one rule that makes that a *modular monolith* and not a big ball of mud: **the contexts know each other only through messages**.

## Context

The context map in [bounded-contexts-and-context-map.md](../01-strategic-design/bounded-contexts-and-context-map.md) already said Ordering needs stock to be reserved before an order is confirmed. Now Inventory exists as code, with its own Domain, Application and Infrastructure projects, its own database and its own outbox and inbox.

```text
Ordering.Domain <- Ordering.Application <- Ordering.Infrastructure ─┐
                         │                                         ├─ Ordering.Api (composition root)
Inventory.Domain <- Inventory.Application <- Inventory.Infrastructure ┘
        both Application layers and both Infrastructures ──> Shared.Contracts, Shared.Messaging
```

`Ordering.Api` is the only project that references both contexts, because something has to wire them together. Everything else is checked by [ModularMonolithTests](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs): no Ordering project references an Inventory project or the other way round, and the compiled assemblies do not either.

## Decision

- Contexts exchange **integration events**: plain records in [Shared.Contracts](../../src/Shared.Contracts/IntegrationEvent.cs) ([why one project: ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md)).
- They travel over an [`IIntegrationEventBus`](../../src/Shared.Messaging/IIntegrationEventBus.cs). The in-memory implementation ([InMemoryMessageBus](../../src/Shared.Messaging/InMemoryMessageBus.cs)) can be replaced by a real broker without touching either context.
- A publisher writes the message in its own database transaction (outbox), so a message exists **if and only if** the change that caused it was committed ([outbox-pattern.md](../05-infrastructure/outbox-pattern.md)). A consumer records the message id in its own inbox in the same transaction as its reaction ([inbox-idempotency.md](inbox-idempotency.md)).
- The conversation is run by one explicit class, [`OrderFulfillmentProcess`](../../src/Ordering.Application/Fulfillment/OrderFulfillmentProcess.cs) ([saga-and-eventual-consistency.md](saga-and-eventual-consistency.md)).

| Message | Published by | Consumed by | Meaning |
|---|---|---|---|
| [`OrderSubmittedIntegrationEvent`](../../src/Shared.Contracts/Ordering/OrderSubmittedIntegrationEvent.cs) | Ordering | Inventory | "reserve these SKUs and quantities for this order" |
| [`OrderCancelledIntegrationEvent`](../../src/Shared.Contracts/Ordering/OrderCancelledIntegrationEvent.cs) | Ordering | Inventory | "give back whatever you reserved" |
| [`StockReservedIntegrationEvent`](../../src/Shared.Contracts/Inventory/StockReservedIntegrationEvent.cs) | Inventory | Ordering | "all lines reserved" |
| [`StockReservationFailedIntegrationEvent`](../../src/Shared.Contracts/Inventory/StockReservationFailedIntegrationEvent.cs) | Inventory | Ordering | "none reserved", with a machine-readable reason |

Every message carries a unique `EventId` (the inbox key), a `CorrelationId` (one order's conversation, copied into every reply and into the logs) and `OccurredOn`.

## Why Contracts exist at all

If Inventory referenced `Ordering.Application` to read an `OrderSubmitted` type, Inventory would compile against Ordering's internals: any refactor in Ordering could break Inventory, and extracting Inventory later would drag Ordering along. A contracts project is the **published language** of the integration: small, deliberate, versioned, the only thing both sides may depend on. It contains no behaviour and no domain types, so it cannot smuggle a rule from one context into the other.

## Integration events versus domain events

| | Domain event | Integration event |
|---|---|---|
| Audience | the same context | other contexts |
| Lives in | Domain (`Ordering.Domain.Orders.Events`) | `Shared.Contracts` |
| Shape | rich, uses value objects (`OrderId`, `Money`) | primitives only |
| Delivered | in-process, before the commit ([ADR-0010](../08-decision-records/adr-0010-domain-events-dispatched-before-commit.md)) | through outbox → bus → inbox, after the commit, at least once |
| Can change freely? | yes | no, it is a contract |

A domain-event handler *translates*: [`OrderSubmittedEventHandler`](../../src/Ordering.Application/Orders/EventHandlers/OrderSubmittedEventHandler.cs) starts the process, which publishes the integration event through [`IIntegrationEventPublisher`](../../src/Ordering.Application/Abstractions/IIntegrationEventPublisher.cs) (an outbox write). Integration events never appear in a Domain project: an architecture rule forbids it. More in [domain-events-vs-integration-events.md](../04-application-layer/domain-events-vs-integration-events.md).

## What we duplicated on purpose

| Duplicated | Where | Why it is not shared |
|---|---|---|
| `Sku`, `Quantity` value objects | [Inventory.Domain/Stock](../../src/Inventory.Domain/Stock/Sku.cs) and Ordering.Domain | Each context owns its model and its rules; Inventory's `Quantity` may reach zero, Ordering's may not. A shared type would force one meaning on both. |
| `Entity`, `AggregateRoot`, `Result`, `Error` base types | each Domain | A shared "kernel" project would be a dependency both must change together. Cost: some copy-paste. |
| Dispatchers, decorators, validation | each Application | Each context may change its pipeline (Inventory has a concurrency-retry decorator Ordering does not). |
| Outbox, inbox, version-token code | each Infrastructure | Each has its own database, tables and tuning. |

The price is real (a bug fix may be needed twice); the gain is that either context can be changed, tested or extracted alone. In production you would share a *small, stable* kernel only if the duplication started to hurt.

## Common mistakes

- Sharing `Sku` as one class "to avoid duplication": the contexts are now coupled through it, and the first context-specific rule breaks the other.
- Publishing a domain event class as the integration event.
- Putting the messages in one of the contexts "because it owns them" and referencing that project from the other.
- Reading the other context's database "just this once": the schemas are private ([multi-database-on-sqlite.md](multi-database-on-sqlite.md)).
- Letting the API composition root grow logic because it is the only place that sees both.

## Exercise for the reader

Add a `StockLow` message from Inventory to a (future) Catalog context. Which files do you add, which do you change, and which architecture test would stop you if you referenced `Inventory.Domain` from Catalog?

## Related documents

[Bounded contexts and context map](../01-strategic-design/bounded-contexts-and-context-map.md) · [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md) · [The transactional outbox](../05-infrastructure/outbox-pattern.md) · [Inbox and idempotent consumers](inbox-idempotency.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
