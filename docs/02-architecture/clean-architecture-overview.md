# Clean Architecture overview

> Prerequisite: [01-strategic-design](../01-strategic-design/how-to-read-this-section.md) explains *what* we build. This section explains *how the code is arranged* so that what we learned there stays protected.

## The dependency rule

> **Source code dependencies point inwards only.** An inner layer must never mention anything declared in an outer layer.

Our four projects, and who is allowed to reference whom (an arrow means "depends on"):

```mermaid
flowchart BT
  classDef inner fill:#fff9c4,stroke:#8a7f00,color:#000
  classDef mid fill:#ffe0b2,stroke:#c05621,color:#000
  classDef outer fill:#d9c2ff,stroke:#6b46c1,color:#000
  classDef root fill:#a8d0ff,stroke:#2b6cb0,color:#000

  DOM["Ordering.Domain<br/>rules and model<br/>depends on NOTHING"]:::inner
  APP["Ordering.Application<br/>use cases and ports"]:::mid
  INF["Ordering.Infrastructure<br/>EF Core, SQLite, adapters"]:::outer
  API["Ordering.Api<br/>composition root, HTTP"]:::root

  APP --> DOM
  INF --> APP
  INF --> DOM
  API --> INF
  API --> APP
  API --> DOM
```

The rule is checked on every `dotnet test` by [Ordering.Architecture.Tests](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs); see [architecture-tests.md](architecture-tests.md).

### But the database is "below" the application, isn't it?

At **run time** the call goes API → Application → database. At **compile time** the arrow between Application and Infrastructure is reversed. That reversal is the whole trick, and it is visible in about twenty lines of real code:

```mermaid
flowchart LR
  classDef code fill:#fff9c4,stroke:#8a7f00,color:#000
  classDef port fill:#d9c2ff,stroke:#6b46c1,color:#000

  EP["SubmitOrder endpoint<br/>(Api)"]:::code
  UC["SubmitOrderCommandHandler<br/>(Application)"]:::code
  PORT["IOrderRepository<br/>PORT, owned by the Domain"]:::port
  AD["OrderRepository<br/>ADAPTER (Infrastructure)"]:::code
  DB[("SQLite file")]

  EP -->|"calls (run time)"| UC
  UC -->|"calls (run time)"| PORT
  AD -.->|"implements (compile time)"| PORT
  AD -->|"calls (run time)"| DB
```

| Piece | File |
|---|---|
| The endpoint only translates HTTP | [SubmitOrder.cs](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs) |
| The use case orchestrates: load, one domain call, return | [SubmitOrderCommandHandler](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs) |
| The port: the Domain's own words for what it needs | [IOrderRepository.cs](../../src/Ordering.Domain/Orders/IOrderRepository.cs) |
| The adapter implements the port | [OrderRepository.cs](../../src/Ordering.Infrastructure/Persistence/Repositories/OrderRepository.cs) |
| The composition root connects port to adapter | [Program.cs](../../src/Ordering.Api/Program.cs) and [DependencyInjection.cs](../../src/Ordering.Infrastructure/DependencyInjection.cs) |

The handler can be unit tested with a hand-written fake repository and no database ([UseCaseFlowTests.cs](../../tests/Ordering.Application.UnitTests/Orders/UseCaseFlowTests.cs)). That testability is what the rule buys. The same request followed through every layer, hop by hop, is in [request-lifecycle.md](../06-presentation/request-lifecycle.md).

## What goes in each layer, and what must NEVER go there

| Layer | Contains | Must NEVER contain | Enforced by |
|---|---|---|---|
| **[Domain](../../src/Ordering.Domain/)** | Entities, aggregate roots, value objects, domain events, domain exceptions, business rules (the INV-ORD-nn invariants in [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md)). Today: the building blocks [Entity](../../src/Ordering.Domain/Abstractions/Entity.cs), [AggregateRoot](../../src/Ordering.Domain/Abstractions/AggregateRoot.cs), [ValueObject](../../src/Ordering.Domain/Abstractions/ValueObject.cs). | Any package or project reference. EF Core, ASP.NET, JSON attributes, SQL, `DateTime.Now`, configuration, logging. Public setters. Mutable collections exposed. References to Application, Infrastructure, Api. | `LayerDependencyTests`, `DomainModelRulesTests`, `ProjectReferenceTests` |
| **[Application](../../src/Ordering.Application/)** | Use cases (commands and queries), the ports Infrastructure must implement, application-level DTOs, orchestration of aggregates, transaction boundaries. Examples: the [command and query handlers](../../src/Ordering.Application/Orders/Commands/SubmitOrder.cs), the [dispatchers](../../src/Ordering.Application/Messaging/CommandDispatcher.cs) and ports such as [IUnitOfWork](../../src/Ordering.Application/Abstractions/IUnitOfWork.cs). | Business rules that belong to one aggregate (those go in Domain). EF Core, SQLite, ASP.NET types (`HttpContext`, `IResult`), SQL, file system paths. A DI container reference. | `LayerDependencyTests`, `ProviderIsolationTests`, `ProjectReferenceTests` |
| **[Infrastructure](../../src/Ordering.Infrastructure/)** | Adapters for the ports: EF Core `DbContext`, mappings, repositories, the SQLite-specific code (only under [`Persistence/SqliteSpecific`](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs)), later: outbox, clock, e-mail. | Business decisions. References to the Api or ASP.NET. SQLite types outside the `SqliteSpecific` namespace. | `LayerDependencyTests`, `ProviderIsolationTests` |
| **[Api](../../src/Ordering.Api/)** | The composition root: reads configuration, registers services, maps HTTP to use cases and results back to HTTP. | Business logic. Direct use of EF Core or SQLite. "If the order is over the limit then ..." | `LayerDependencyTests` ("does not touch the database directly") |

Rule of thumb for any line of code: *"If I replaced the web framework, the database, and the UI tomorrow, would this line have to change?"* If not, it belongs in Domain or Application.

## How this differs from classic 3-tier (N-tier)

```mermaid
flowchart TB
  subgraph NTIER["Classic N-tier: dependencies point DOWN to the database"]
    direction TB
    N1["Presentation (controllers)"] --> N2["Business logic layer"] --> N3["Data access layer"] --> N4[("Database schema")]
  end
  subgraph CLEAN["Clean Architecture: dependencies point IN to the domain"]
    direction TB
    C1["Api"] --> C2["Application"] --> C3["Domain"]
    C4["Infrastructure (EF Core, SQLite)"] --> C2
  end
```

| | Classic N-tier | This solution |
|---|---|---|
| **Direction of dependency** | Presentation → Business → Data → **Database**. Everything ultimately depends on the schema. | Everything depends on the **Domain**. The database is a detail that depends on Application, not the other way round. |
| **Where the model comes from** | Usually generated from or shaped by tables. Entities mirror rows. | Shaped by the business rules. Persistence is mapped *to* the model. |
| **Business layer references** | The data access types (`DbContext`, repository implementations, sometimes `IQueryable`). | Only interfaces it defines itself (ports). |
| **Testing business rules** | Needs a database, or heavy mocking of data access. | Domain tests need nothing; Application tests need a tiny fake ([example](../../tests/Ordering.Application.UnitTests/Orders/UseCaseFlowTests.cs)). |
| **Swapping the database** | Touches the business layer (queries, types, transaction handling leak upward). | Replace the Infrastructure adapters. See [ADR-0001](../08-decision-records/adr-0001-sqlite-instead-of-postgres.md) and the `SqliteSpecific` convention in [ADR-0002](../08-decision-records/adr-0002-clean-architecture-solution-layout.md). |
| **Cost** | Fewer projects, fewer interfaces. | More projects, more indirection, a mapping step. |

N-tier is not "wrong": for a CRUD admin screen with no rules it is the right choice, and cheaper. Clean Architecture pays off when business rules are the valuable, changing part. See [domain-overview.md](../01-strategic-design/domain-overview.md) for why Ordering qualifies as core.

## Decision: adopt the dependency rule with four projects

### Context
The strategic design identified Ordering as the core subdomain with real invariants, and Catalog and Inventory as supporting contexts to come. The environment constraints ([CLAUDE.md](../../CLAUDE.md)) require everything to run on the .NET SDK and NuGet only.

### Decision
Four production projects (Domain, Application, Infrastructure, Api) with the reference graph above, enforced by tests rather than by good intentions. Details and the alternative in [solution-structure.md](solution-structure.md); the supporting decisions are in [ADR-0002](../08-decision-records/adr-0002-clean-architecture-solution-layout.md).

### Why
- The domain model is the asset; it should compile with no knowledge of how it is stored or served.
- Compiler-enforced references make the wrong dependency *impossible to type*, and the architecture tests catch what the compiler cannot.
- It keeps the persistence provider swappable, a standing project rule.

### Alternatives considered
- **Classic N-tier** (Presentation / Business / Data): simpler, but the business layer ends up depending on persistence.
- **Single project with folders**: see [solution-structure.md](solution-structure.md).
- **Vertical slices only** (feature folders, no layers): excellent for CRUD-heavy features, but it hides the very boundaries this project exists to teach.

### Trade-offs
- More files and indirection for a tiny app (the health endpoint crosses four projects). Honest: this is deliberately over-structured for the *current* size, so the structure is already in place when the Ordering rules arrive.
- Mapping between layers (domain ↔ persistence ↔ API contracts) is manual work.
- Newcomers have to learn "ports and adapters" vocabulary.

### Common mistakes
- Putting the interface *in Infrastructure* next to its implementation. A port belongs to the layer that **needs** it.
- A "Common" or "Shared" project everyone references. It silently becomes a second Domain with no rules.
- Letting EF Core entities double as domain entities "to save mapping". It drags persistence concerns (parameterless constructors, public setters) into the Domain.
- Calling the DbContext from the Api "just for this one endpoint".
- Treating the rule as a folder convention. Folders do not stop a `using`; project references and architecture tests do.
- Thinking the Application layer is where all logic goes. Rules of one aggregate belong **in the aggregate**.

### What a real production system would add
Cross-cutting concerns (logging, validation pipeline, authentication/authorization, transactions per use case), and API contracts versioning. None are needed for the health endpoint; each gets its own decision when it appears. (Logging, validation and transactions per use case arrived with [ADR-0007](../08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md); the transactional outbox with [outbox-pattern.md](../05-infrastructure/outbox-pattern.md).)

## Related documents

[ADR-0002](../08-decision-records/adr-0002-clean-architecture-solution-layout.md) · [Solution structure](solution-structure.md) · [How to read this section (for N-tier / CRUD developers)](../01-strategic-design/how-to-read-this-section.md) · [Architecture tests](architecture-tests.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
