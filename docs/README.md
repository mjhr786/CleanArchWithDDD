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
| [01-strategic-design](01-strategic-design/how-to-read-this-section.md) | Domain, language, event storm, context map, aggregates | written (no code yet) |
| 02-domain-model | Aggregates, entities, value objects, domain events | planned |
| 03-application-layer | Commands, queries, dispatcher, mappings | planned |
| 04-infrastructure | EF Core, SQLite specifics, repositories | planned |
| 05-api | Minimal APIs, error handling | planned |
| 06-testing | Domain, integration and architecture tests | planned |
| 07-architecture-rules | Dependency rules enforced with NetArchTest | planned |
| [08-decision-records](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | ADRs | ADR-0001 accepted |

### Strategic design (start here)

| Doc | What it answers |
|---|---|
| [how-to-read-this-section.md](01-strategic-design/how-to-read-this-section.md) | Reading order; CRUD vs DDD with one worked example |
| [domain-overview.md](01-strategic-design/domain-overview.md) | Business scenario, actors, core/supporting/generic subdomains |
| [ubiquitous-language.md](01-strategic-design/ubiquitous-language.md) | Glossary and terms that differ per context |
| [event-storming.md](01-strategic-design/event-storming.md) | Events, commands, policies, read models, hot spots |
| [bounded-contexts-and-context-map.md](01-strategic-design/bounded-contexts-and-context-map.md) | Ordering / Catalog / Inventory relationships and contracts |
| [aggregates-and-invariants.md](01-strategic-design/aggregates-and-invariants.md) | The Order aggregate, numbered invariants INV-ORD-01..13, transaction boundary |

### Decision records

| ADR | Title | Status |
|---|---|---|
| [ADR-0001](08-decision-records/adr-0001-sqlite-instead-of-postgres.md) | SQLite instead of PostgreSQL | Accepted |
