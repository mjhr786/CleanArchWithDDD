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
| [02-architecture](02-architecture/clean-architecture-overview.md) | Dependency rule, solution structure, architecture tests | written (code: skeleton + health endpoint) |
| [03-domain-layer](03-domain-layer/entities-vs-value-objects.md) | Entities, value objects, the Order aggregate, events, Result, domain services, specifications | written (code: Ordering.Domain + unit tests) |
| 04-application-layer | Commands, queries, dispatcher, mappings | planned |
| 05-infrastructure | EF Core mappings, SQLite specifics, repositories | planned |
| 06-api | Minimal APIs for orders, error handling | planned |
| 07-testing | Domain, integration and testing strategy | planned |
| [08-decision-records](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | ADRs | ADR-0001 to 0006 |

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

### Running it

```text
dotnet build
dotnet test
dotnet run --project src/Ordering.Api      then GET http://localhost:5080/health
```

The SQLite file path is `Persistence:DatabasePath` in [appsettings.json](../src/Ordering.Api/appsettings.json). Nothing else is needed.

### Decision records

| ADR | Title | Status |
|---|---|---|
| [ADR-0001](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | SQLite instead of PostgreSQL | Accepted |
| [ADR-0002](08-decision-records/adr-0002-clean-architecture-solution-layout.md) | Clean Architecture solution layout, composition root, SQLite isolation convention | Accepted |
| [ADR-0003](08-decision-records/adr-0003-test-stack-versions.md) | Test stack versions (FluentAssertions 7.x, xUnit v2) | Accepted, needs your confirmation |
| [ADR-0004](08-decision-records/adr-0004-outside-values-enter-as-arguments.md) | Order limit and current time enter the aggregate as arguments | Accepted |
| [ADR-0005](08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md) | `Result` for expected failures, exceptions for programming errors | Accepted |
| [ADR-0006](08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md) | Repository interfaces live in the Domain | Accepted |
