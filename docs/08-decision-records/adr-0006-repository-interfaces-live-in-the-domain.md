# ADR-0006: Repository interfaces live in the Domain; implementations live in Infrastructure

**Status:** Accepted

Related: [IOrderRepository.cs](../../src/Ordering.Domain/Orders/IOrderRepository.cs), [ICustomerRepository.cs](../../src/Ordering.Domain/Customers/ICustomerRepository.cs), [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md), [ADR-0002](adr-0002-clean-architecture-solution-layout.md), [domain-services-and-specifications.md](../03-domain-layer/domain-services-and-specifications.md).

## Context

Application code must load and store aggregates, but the Domain and Application layers must not depend on EF Core or SQLite ([CLAUDE.md](../../CLAUDE.md)). Something has to describe "give me an order by id" without saying how.

## Decision

- One repository **interface per aggregate root** is declared **in the Domain**, in the language of the domain: `IOrderRepository` (`GetByIdAsync`, `ListAsync(Specification<Order>)`, `Add`) and `ICustomerRepository`.
- **Implementations live in Infrastructure** (EF Core: [`OrderRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs), [`CustomerRepository`](../../src/Ordering.Infrastructure/Persistence/Repositories/CustomerRepository.cs)) and are registered in the composition root.
- No `Update`/`Delete`/`Save`: loaded aggregates are tracked by the unit of work, whose boundary is the unit-of-work decorator ([ADR-0007](adr-0007-explicit-dispatcher-and-decorator-pipeline.md)). No repository for `OrderLine`: only roots have repositories.
- An [architecture test](../../tests/Ordering.Architecture.Tests/NamespaceConventionTests.cs) fails if a type named `*Repository` in the Domain is not an interface.

## Why

- **Dependency inversion.** The Domain *defines* what it needs; Infrastructure *depends on* that definition. Dependencies still point inward, even though at runtime data flows outward to the database. If the interface lived in Infrastructure, Application would have to reference Infrastructure, and the dependency rule would break.
- **The interface is part of the domain's language**: "load an order by `OrderId`", "find orders satisfying this rule". Specifications are domain concepts, so the port that accepts them belongs beside them.
- **Swappable persistence**: replace SQLite with Postgres by writing a new implementation; Domain and Application do not change.

## Alternatives considered

- **Interface in Application, next to the use cases** (a common variant). Equally valid for Clean Architecture; we chose Domain because specifications and aggregates are Domain types and the interface describes aggregate persistence rather than a use case. Either way: never in Infrastructure.
- **Use `DbContext` directly in handlers** (no repository). Less code and fine for CRUD, but handlers then know EF and SQLite, which our rules forbid, and the aggregate loading rules (always load the whole aggregate) are not stated anywhere.
- **Generic `IRepository<T>`.** Offers `Update(T)` and `GetAll()` for types that should not have them (`OrderLine`), and hides the question "what queries does the domain really need?".

## Trade-offs

- More interfaces and mappings than "just use EF".
- Leaky-abstraction risk: `Specification<T>` exposes an `Expression`, so implementations must support translating it (we verify with SQLite tests later).
- Query-heavy screens do not use these repositories; they use separate read models.

## What would change in production

- Optimistic concurrency exceptions mapped to a domain-level conflict result.
- A unit-of-work abstraction in Application (or `SaveChanges` at the end of each command).
- Paging and projection for large lists (specifications return aggregates, which is not for lists of thousands).

## Common mistakes

- Putting the interface in Infrastructure "next to the implementation".
- One repository per table instead of per aggregate root.
- Returning `IQueryable<Order>` from a repository, leaking the provider to callers.
- Adding `Save()` to a repository, so each repository commits on its own and a command touching two aggregates is no longer one transaction.
- Letting repository methods contain business rules.

## Related documents

[Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [ADR-0002](adr-0002-clean-architecture-solution-layout.md) · [Domain services and specifications](../03-domain-layer/domain-services-and-specifications.md) · [ADR-0007](adr-0007-explicit-dispatcher-and-decorator-pipeline.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
