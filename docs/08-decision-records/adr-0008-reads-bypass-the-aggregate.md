# ADR-0008: Reads bypass the aggregate (lightweight CQRS, one database)

**Status:** Accepted

Related: [IOrderReadRepository.cs](../../src/Ordering.Application/Abstractions/IOrderReadRepository.cs), [GetOrderById.cs](../../src/Ordering.Application/Orders/Queries/GetOrderById.cs), [ApplicationRules.cs](../../tests/Ordering.Architecture.Tests/Rules/ApplicationRules.cs), [cqrs-explained.md](../04-application-layer/cqrs-explained.md), [ADR-0006](adr-0006-repository-interfaces-live-in-the-domain.md).

## Context

[ADR-0006](adr-0006-repository-interfaces-live-in-the-domain.md) gave the write side a repository that loads **whole aggregates**. Screens need lists, pages and summaries. Serving them through aggregates is wasteful and pushes display needs into the model.

## Decision

- Queries are answered by a separate port, **`IOrderReadRepository`**, owned by Application, returning **DTOs** (`OrderDto`, `OrderSummaryDto`, `PagedResult<T>`) built by a projection straight from the data store.
- **Query handlers depend on that port only.** No aggregate, no `IOrderRepository`, no domain type at all, enforced by an architecture rule with a deliberately bad fixture (`QueryHandlersDependingOnTheDomain`, `BadQueryHandler`).
- **DTOs are primitives only** so the HTTP contract is independent of the domain model, enforced by `ContractTypesExposingDomainTypes` (also covering commands and integration events).
- Commands return an id or `Unit`, never a read model.
- Same database and schema; no eventual consistency to explain yet.

## Why

- **Cost.** A list screen should not rehydrate 20 aggregates and all their lines to print 20 totals.
- **Protecting the model.** If reads must go through `Order`, `Order` grows getters, lazy collections and "convenience" properties; the architecture rules about private state would erode.
- **Clear contract.** DTOs make the API surface explicit and stable while the domain evolves.
- **No cost in consistency.** Reading the same database means a client always sees its own writes.

## Alternatives considered

- **Reuse `IOrderRepository` and map aggregates to DTOs in the handler.** Fewer ports; slower reads and constant pressure on the aggregate's shape.
- **Return `IQueryable` from the read port.** Flexible for callers; leaks the provider into Application.
- **Separate read database with projections from day one.** The right answer at scale, but it adds eventual consistency, synchronization and rebuild tooling that this phase has no need for.
- **Full event sourcing.** See [cqrs-explained.md](../04-application-layer/cqrs-explained.md).

## Trade-offs

- Two paths to maintain; a new field on the order screen touches the DTO and the projection.
- The read adapter duplicates a little knowledge (status names as strings, totals as decimals) that the domain also owns. The projection tests against real SQLite ([ReadModelTests](../../tests/Ordering.Infrastructure.IntegrationTests/ReadModelTests.cs)) guard against drift.
- A heavy read can still contend with writes on the same database.

## What would change in production

- Read replicas or a dedicated read store updated by projections from integration events, with a consistency indicator in the UI.
- Caching for hot reads, with invalidation on the relevant events.
- Keyset instead of offset paging for large lists, and stable sort keys (orders currently have no timestamp in the model, so the adapter will define the order).

## Common mistakes

- Loading an aggregate "just to read one field" in a query handler.
- Returning an `Order` (or a DTO containing `Money`) from the read port.
- Applying business rules in the read model that the domain also needs (make them a specification instead).
- Treating "CQRS" as a mandate for two databases or a message bus.

## Related documents

[CQRS explained: what we did, what more exists, and when not to](../04-application-layer/cqrs-explained.md) · [ADR-0006](adr-0006-repository-interfaces-live-in-the-domain.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
