# Documentation index

This folder explains **why** the code is shaped the way it is. It is written for a .NET developer learning DDD and Clean Architecture, so every document points at real files and classes in this repo rather than generic theory.

Standing project rules live in [../CLAUDE.md](../CLAUDE.md).

## Environment constraint

This project must run with **only the .NET SDK and NuGet packages**: no Docker, no external services, no global tools or installs. As a result the database is **SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`), not PostgreSQL, and integration tests use SQLite in-memory with a shared open connection. The persistence provider is kept swappable: Domain and Application know nothing about SQLite.

See [ADR-0001: SQLite instead of PostgreSQL](08-decision-records/adr-0001-sqlite-instead-of-postgres.md).

## Template for every decision document

Each architectural decision is documented with these sections:

1. **Context** — the situation and forces at play.
2. **Decision** — what we chose, stated plainly.
3. **Why** — the reasoning.
4. **Alternatives considered** — and why they lost.
5. **Trade-offs** — what we gave up.
6. **Common mistakes** — pitfalls people hit with this decision.

ADRs add **What would change in production** where the teaching version deliberately simplifies.

Rules: link to real files with relative paths, and don't link to files that don't exist yet.

## Index

| Section | Topic | Status |
|---|---|---|
| [01-strategic-design](01-strategic-design/how-to-read-this-section.md) | Domain, language, event storm, context map, aggregates | written |
| [02-architecture](02-architecture/clean-architecture-overview.md) | Dependency rule, solution structure, architecture tests | written |
| [03-domain-layer](03-domain-layer/entities-vs-value-objects.md) | Entities, value objects, the Order aggregate, events, Result, domain services, specifications | written (code: Ordering.Domain + unit tests) |
| [04-application-layer](04-application-layer/use-cases-and-handlers.md) | Commands, queries, dispatcher, decorators, validation, ports | written (code: Ordering.Application + unit tests) |
| [05-infrastructure](05-infrastructure/persistence-ignorance-and-ef-mapping.md) | EF Core mapping, repositories, outbox, concurrency, anti-corruption layer, SQLite ledger | written (code: Ordering.Infrastructure + integration tests) |
| [06-presentation](06-presentation/request-lifecycle.md) | Thin endpoints, ProblemDetails, idempotency, observability, the request lifecycle | written (code: Ordering.Api + API integration tests) |
| [07-integration](07-integration/bounded-context-integration.md) | Second bounded context (Inventory), integration events, saga, inbox, modular monolith | written (code: Inventory.*, Shared.*, Integration.Tests) |
| 09-testing | Domain, integration and testing strategy | planned |
| [08-decision-records](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | ADRs | ADR-0001 to 0016 |

### Strategic design (start here)

| Doc | What it answers |
|---|---|
| [how-to-read-this-section.md](01-strategic-design/how-to-read-this-section.md) | Reading order; CRUD vs DDD with one worked example |
| [domain-overview.md](01-strategic-design/domain-overview.md) | Business scenario, actors, core/supporting/generic subdomains |
| [ubiquitous-language.md](01-strategic-design/ubiquitous-language.md) | Glossary and terms that differ per context |
| [event-storming.md](01-strategic-design/event-storming.md) | Events, commands, policies, read models, hot spots |
| [bounded-contexts-and-context-map.md](01-strategic-design/bounded-contexts-and-context-map.md) | Ordering / Catalog / Inventory relationships and contracts |
| [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md) | The Order aggregate, numbered invariants INV-ORD-01..13, transaction boundary |

### Architecture

| Doc | What it answers |
|---|---|
| [clean-architecture-overview.md](02-architecture/clean-architecture-overview.md) | The dependency rule with our projects; what goes in / never goes in each layer; how it differs from N-tier |
| [solution-structure.md](02-architecture/solution-structure.md) | Why each project exists, the reference graph, single-project alternative |
| [architecture-tests.md](02-architecture/architecture-tests.md) | How the rules are enforced and how to break one on purpose |

### Domain layer

| Doc | What it answers |
|---|---|
| [entities-vs-value-objects.md](03-domain-layer/entities-vs-value-objects.md) | Identity vs value equality; strongly typed ids; self-validating value objects |
| [aggregates-and-consistency-boundaries.md](03-domain-layer/aggregates-and-consistency-boundaries.md) | Why `Order` is small, reference by ID, one transaction per aggregate, the state machine |
| [domain-events.md](03-domain-layer/domain-events.md) | What events are; raised vs dispatched; outbox note |
| [result-vs-exceptions.md](03-domain-layer/result-vs-exceptions.md) | Which failures are values and which are exceptions |
| [domain-services-and-specifications.md](03-domain-layer/domain-services-and-specifications.md) | `OrderPricingPolicy` and reusable business rules |
| [anemic-vs-rich-domain-model.md](03-domain-layer/anemic-vs-rich-domain-model.md) | Before/after with a real bug the anemic model allows |

### 04-application-layer

| Doc | One-line summary |
|---|---|
| [use-cases-and-handlers.md](04-application-layer/use-cases-and-handlers.md) | What a handler does and does not do; the "fat handler" anti-example; why decorator order matters |
| [cqrs-explained.md](04-application-layer/cqrs-explained.md) | Lightweight CQRS as built, what full CQRS/event sourcing add, when not to use them |
| [domain-events-vs-integration-events.md](04-application-layer/domain-events-vs-integration-events.md) | Two kinds of event, the dispatch-inside-the-save flow, handler failure |
| [validation-strategy.md](04-application-layer/validation-strategy.md) | Input vs application vs domain validation, and not duplicating rules |
| [ports-and-adapters.md](04-application-layer/ports-and-adapters.md) | The hexagon of this app (Mermaid), every port and its adapter |

### 05-infrastructure

| Doc | One-line summary |
|---|---|
| [persistence-ignorance-and-ef-mapping.md](05-infrastructure/persistence-ignorance-and-ef-mapping.md) | How a rich model maps to EF Core, and every compromise it cost |
| [repository-and-unit-of-work.md](05-infrastructure/repository-and-unit-of-work.md) | Why no `IQueryable`, and why the DbContext already is the unit of work |
| [outbox-pattern.md](05-infrastructure/outbox-pattern.md) | The dual-write problem, happy and crash paths, several instances in production |
| [optimistic-concurrency.md](05-infrastructure/optimistic-concurrency.md) | Our `Version` token vs `rowversion` vs `xmin`, with a conflict diagram |
| [anti-corruption-layer.md](05-infrastructure/anti-corruption-layer.md) | The Catalog's model beside ours, and the translator |
| [sqlite-vs-production-database.md](05-infrastructure/sqlite-vs-production-database.md) | Every SQLite compromise and its production alternative |

### 06-presentation

| Doc | What it teaches |
|---|---|
| [request-lifecycle.md](06-presentation/request-lifecycle.md) | **Start here.** One `POST submit` through every layer and hop, with the file and the architecture rule at each step |
| [thin-endpoints-fat-domain.md](06-presentation/thin-endpoints-fat-domain.md) | A fat endpoint vs ours, and what an endpoint may do |
| [error-handling-and-problem-details.md](06-presentation/error-handling-and-problem-details.md) | The full error to HTTP status table and example responses |
| [idempotency.md](06-presentation/idempotency.md) | `Idempotency-Key`, replay, and the concurrent-duplicate race |
| [observability.md](06-presentation/observability.md) | Correlation ids, log scopes, liveness vs readiness, outbox lag as a health signal |

### 07-integration

| Doc | What it teaches |
|---|---|
| [bounded-context-integration.md](07-integration/bounded-context-integration.md) | Context map recap, why contracts exist, integration vs domain events, what we duplicated on purpose |
| [saga-and-eventual-consistency.md](07-integration/saga-and-eventual-consistency.md) | `OrderFulfillmentProcess`: happy path, compensation, late cancellation, timeout, state diagram, orchestration vs choreography |
| [inbox-idempotency.md](07-integration/inbox-idempotency.md) | The inbox table, the same-transaction guarantee, duplicates, out-of-order messages, the unique-constraint race |
| [multi-database-on-sqlite.md](07-integration/multi-database-on-sqlite.md) | One database per context, what SQLite cannot demonstrate, production changes |
| [modular-monolith-vs-microservices.md](07-integration/modular-monolith-vs-microservices.md) | Trade-offs and a step-by-step extraction checklist |

### Running it

```text
dotnet build
dotnet test
dotnet run --project src/Ordering.Api      then GET http://localhost:5080/health/ready  (or open src/Ordering.Api/requests/ordering.http)
```

The SQLite file path is `Persistence:DatabasePath` in [appsettings.json](../src/Ordering.Api/appsettings.json). Nothing else is needed.

### Decision records

| ADR | Title | Status |
|---|---|---|
| [ADR-0001](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | SQLite instead of PostgreSQL | Accepted |
| [ADR-0002](08-decision-records/adr-0002-clean-architecture-solution-layout.md) | Clean Architecture solution layout, composition root, SQLite isolation convention | Accepted |
| [ADR-0003](08-decision-records/adr-0003-test-stack-versions.md) | Test stack versions (FluentAssertions 7.x, xUnit v2) | Accepted, confirmed |
| [ADR-0004](08-decision-records/adr-0004-outside-values-enter-as-arguments.md) | Order limit and current time enter the aggregate as arguments | Accepted |
| [ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) | `Result` for expected failures, exceptions for programming errors | Accepted |
| [ADR-0006](08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md) | Repository interfaces live in the Domain | Accepted |
| [ADR-0007](08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md) | Explicit command/query dispatcher with a decorator pipeline | Accepted |
| [ADR-0008](08-decision-records/adr-0008-reads-bypass-the-aggregate.md) | Reads bypass the aggregate (lightweight CQRS) | Accepted |
| [ADR-0009](08-decision-records/adr-0009-domain-events-dispatched-after-commit.md) | Domain events dispatched after commit; integration events are separate contracts | Partly superseded by ADR-0010 |
| [ADR-0010](08-decision-records/adr-0010-domain-events-dispatched-before-commit.md) | Domain events are dispatched inside the save, before the commit | Accepted |
| [ADR-0011](08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md) | Transactional outbox, application-managed version token, SQLite storage conversions | Accepted |
| [ADR-0012](08-decision-records/adr-0012-error-mapping-and-problem-details.md) | One error table, RFC 9457 problem details, structured validation errors | Accepted |
| [ADR-0013](08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md) | Idempotency keys at the HTTP edge, settled by a unique constraint | Accepted |
| [ADR-0014](08-decision-records/adr-0014-all-or-nothing-stock-reservation.md) | Multi-SKU reservation is all-or-nothing in one transaction (`StockReservation` aggregate) | Accepted |
| [ADR-0015](08-decision-records/adr-0015-one-shared-contracts-project.md) | One `Shared.Contracts` project | Accepted |
| [ADR-0016](08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md) | Orchestrated saga, inbox per context, timeout that cancels | Accepted |
