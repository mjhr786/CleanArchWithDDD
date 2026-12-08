# Solution structure

> The *why* of the dependency rule is in [clean-architecture-overview.md](clean-architecture-overview.md). This page is the map: what each project is for, who references whom, and what we considered instead.

## Layout

```text
CleanArchWithDDD.sln
Directory.Build.props      shared compiler settings (net10.0, nullable, warnings as errors)
Directory.Packages.props   the ONLY place package versions are written
.editorconfig              code style, enforced at build time
src/
  Ordering.Domain/             no dependencies at all
  Ordering.Application/        -> Domain, Shared.Contracts, Shared.Messaging
  Ordering.Infrastructure/     -> Application, Domain, Shared.*  (+ EF Core SQLite)
  Ordering.Api/                -> everything below it, both contexts  (composition root)
  Inventory.Domain/            no dependencies at all
  Inventory.Application/       -> Inventory.Domain, Shared.*
  Inventory.Infrastructure/    -> Inventory.Application, Inventory.Domain, Shared.*  (+ EF Core SQLite)
  Shared.Contracts/            no dependencies: integration events as records
  Shared.Messaging/            -> Shared.Contracts: bus abstraction, in-memory bus
tests/
  Ordering.Domain.UnitTests/, Ordering.Application.UnitTests/
  Ordering.Infrastructure.IntegrationTests/, Ordering.Api.IntegrationTests/
  Inventory.Domain.UnitTests/, Inventory.Application.UnitTests/
  Integration.Tests/           cross-context saga scenarios
  Ordering.Architecture.Tests/ layering, boundaries, provider isolation
  Docs.Tests/                  links and type names in the docs
```

Root files: [Directory.Build.props](../../Directory.Build.props), [Directory.Packages.props](../../Directory.Packages.props), [.editorconfig](../../.editorconfig), [.gitignore](../../.gitignore), [CleanArchWithDDD.sln](../../CleanArchWithDDD.sln).

## Reference graph

Production projects of the Ordering context (an arrow means "references"; Inventory mirrors it, see the next section):

```mermaid
flowchart BT
  DOM[Ordering.Domain]
  APP[Ordering.Application]
  INF[Ordering.Infrastructure]
  API[Ordering.Api]
  APP --> DOM
  INF --> APP
  INF --> DOM
  API --> INF
  API --> APP
  API --> DOM
```

Test projects reference what they test (an arrow means "references"):

```mermaid
flowchart BT
  DOM[Ordering.Domain]
  APP[Ordering.Application]
  INF[Ordering.Infrastructure]
  API[Ordering.Api]
  TD[Domain.UnitTests] --> DOM
  TA[Application.UnitTests] --> APP
  TA --> DOM
  TX[Architecture.Tests] --> DOM
  TX --> APP
  TX --> INF
  TX --> API
  TI[Api.IntegrationTests] --> API
  TI --> INF
```

The graph is itself a test: [ProjectReferenceTests.cs](../../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs) parses each `.csproj` and fails if a reference is added or missing.

## Since the Inventory phase: a second context and two shared projects

The graph above is Ordering's. Inventory has the same three layers (`Inventory.Domain` <- `Inventory.Application` <- `Inventory.Infrastructure`), and two small projects sit beside the contexts: [Shared.Contracts](../../src/Shared.Contracts/IntegrationEvent.cs) (the messages, no dependencies) and [Shared.Messaging](../../src/Shared.Messaging/IIntegrationEventBus.cs) (bus abstraction and in-memory implementation). Both contexts' Application and Infrastructure projects reference those two; nothing else crosses. `Ordering.Api` references both contexts and hosts them, the only exception, and the architecture tests say so ([ModularMonolithTests](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs)). See [bounded-context-integration.md](../07-integration/bounded-context-integration.md) and [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md).

## Why each project exists

| Project | Reason it is separate | What is in it today |
|---|---|---|
| [Ordering.Domain](../../src/Ordering.Domain/Ordering.Domain.csproj) | Must compile with **no** dependency, so nothing outside can ever leak in. A separate assembly is the only way the *compiler* guarantees that. | [Entity](../../src/Ordering.Domain/Abstractions/Entity.cs), [AggregateRoot](../../src/Ordering.Domain/Abstractions/AggregateRoot.cs), [ValueObject](../../src/Ordering.Domain/Abstractions/ValueObject.cs), [IDomainEvent](../../src/Ordering.Domain/Abstractions/IDomainEvent.cs) |
| [Ordering.Application](../../src/Ordering.Application/Ordering.Application.csproj) | Orchestrates use cases against ports. Separate so it can be tested with fakes, and so it cannot reference EF Core or ASP.NET. | [CommandDispatcher](../../src/Ordering.Application/Messaging/CommandDispatcher.cs), [Pipelines](../../src/Ordering.Application/Messaging/Pipelines.cs), [Orders/Commands](../../src/Ordering.Application/Orders/Commands/), the ports in [Abstractions](../../src/Ordering.Application/Abstractions/) |
| [Ordering.Infrastructure](../../src/Ordering.Infrastructure/Ordering.Infrastructure.csproj) | The only project allowed to reference EF Core and SQLite. Replacing the database means replacing this project's adapters. | [OrderingDbContext](../../src/Ordering.Infrastructure/Persistence/OrderingDbContext.cs), [DatabaseProbe](../../src/Ordering.Infrastructure/Persistence/DatabaseProbe.cs), [SqliteProviderSetup](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs), [DependencyInjection](../../src/Ordering.Infrastructure/DependencyInjection.cs), [PersistenceOptions](../../src/Ordering.Infrastructure/PersistenceOptions.cs) |
| [Ordering.Api](../../src/Ordering.Api/Ordering.Api.csproj) | The composition root and the HTTP surface. It is the only project that knows all the others, because *someone* has to wire them. | [Program.cs](../../src/Ordering.Api/Program.cs), [Endpoints](../../src/Ordering.Api/Endpoints/Orders/SubmitOrder.cs) (one class per feature), [Contracts](../../src/Ordering.Api/Contracts/OrderResponses.cs), [ProblemFactory](../../src/Ordering.Api/Http/ProblemFactory.cs), [IdempotencyFilter](../../src/Ordering.Api/Idempotency/IdempotencyFilter.cs), [ApiServiceCollectionExtensions](../../src/Ordering.Api/Composition/ApiServiceCollectionExtensions.cs), [AddApplication](../../src/Ordering.Api/Composition/ApplicationServiceCollectionExtensions.cs), [appsettings.json](../../src/Ordering.Api/appsettings.json) |
| [Ordering.Domain.UnitTests](../../tests/Ordering.Domain.UnitTests/Ordering.Domain.UnitTests.csproj) | Pure, millisecond tests of business rules. No I/O. References Domain only. | Tests for the building blocks |
| [Ordering.Application.UnitTests](../../tests/Ordering.Application.UnitTests/Ordering.Application.UnitTests.csproj) | Use-case tests with hand-written fakes for ports. | [CommandHandlerTests](../../tests/Ordering.Application.UnitTests/Orders/CommandHandlerTests.cs), [DecoratorOrderTests](../../tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs) |
| [Ordering.Architecture.Tests](../../tests/Ordering.Architecture.Tests/Ordering.Architecture.Tests.csproj) | Needs to see every assembly to police the boundaries, so it references all four. See [architecture-tests.md](architecture-tests.md). | 30 rule and self-check tests |
| [Ordering.Api.IntegrationTests](../../tests/Ordering.Api.IntegrationTests/Ordering.Api.IntegrationTests.csproj) | Runs the real app in memory over a shared in-memory SQLite connection, as decided in [ADR-0001](../08-decision-records/adr-0001-sqlite-instead-of-postgres.md). | [OrderingApiFactory](../../tests/Ordering.Api.IntegrationTests/OrderingApiFactory.cs), [HappyPathTests](../../tests/Ordering.Api.IntegrationTests/HappyPathTests.cs), [ProblemDetailsTests](../../tests/Ordering.Api.IntegrationTests/ProblemDetailsTests.cs), [IdempotencyTests](../../tests/Ordering.Api.IntegrationTests/IdempotencyTests.cs), [HealthTests](../../tests/Ordering.Api.IntegrationTests/HealthTests.cs) |

Cross-cutting setup:

- **Warnings are errors** and nullable is on, for every project, from one file ([Directory.Build.props](../../Directory.Build.props)).
- **Central package management**: project files name packages but never versions ([Directory.Packages.props](../../Directory.Packages.props)). One place to upgrade; one place to audit licences (see [ADR-0003](../08-decision-records/adr-0003-test-stack-versions.md)).
- **No Docker, no external services**: `dotnet run --project src/Ordering.Api` uses a SQLite file at the path in [appsettings.json](../../src/Ordering.Api/appsettings.json) (`Persistence:DatabasePath`, resolved against the project folder). In Development the schema is created on startup because [appsettings.Development.json](../../src/Ordering.Api/appsettings.Development.json) opts in with `Persistence:ApplyOnStartup` ([sqlite-vs-production-database.md](../05-infrastructure/sqlite-vs-production-database.md)). Then `GET http://localhost:5080/health`.

## Decision: one project per layer and one test project per kind of test

> Written for Ordering (four source projects, four test projects). Inventory repeated the same shape, and two shared projects were added between the contexts: see the section above, [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md) and [ADR-0023](../08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md).

### Context
We need the Domain to be provably free of infrastructure and need the Application layer to be testable without a database, but we also want a layout a newcomer can read in five minutes.

### Decision
One project per layer, one test project per kind of test, reference graph as above. Composition happens in the Api.

### Why
- Project references are the strongest boundary .NET offers: an inner project **cannot compile** if it uses an outer type.
- Separate test projects keep fast unit tests (milliseconds) apart from slower integration tests, so the quick feedback loop stays quick.
- The architecture tests need a place that can see everything.

### Alternatives considered

| Alternative | What it looks like | Why we did not choose it |
|---|---|---|
| **Single project with folders** | `Domain/`, `Application/`, `Infrastructure/`, `Api/` inside one `.csproj` | Fewest moving parts, and fine for a small app. But nothing stops `Domain/Order.cs` from using `Microsoft.EntityFrameworkCore`; only discipline and tests do. We would be teaching the rule without the compiler's help, and the Domain could never be shown to have "no dependencies". |
| **Single project plus architecture tests** | As above, with NetArchTest enforcing folders/namespaces | Workable, and the best fallback if project count hurts. Still allows packages to flow in everywhere; you cannot prove the Domain assembly is dependency-free. |
| **Two projects** (Core = Domain + Application, Infrastructure/Api) | Common in templates | Merges two different rates of change: Domain rules versus use-case orchestration. It allows Domain code to use Application types. |
| **One set of projects per bounded context plus a shared kernel** | `Ordering.*`, `Catalog.*`, `Inventory.*` | This became the shape once Inventory was real (see [ADR-0023](../08-decision-records/adr-0023-modular-monolith-with-a-database-per-context.md)), but **without** a shared kernel: only contracts and messaging are shared. At the time of this decision it was premature, and the context map warns against a shared kernel ([bounded-contexts-and-context-map.md](../01-strategic-design/bounded-contexts-and-context-map.md)). The `Ordering.` prefix leaves room for it. |
| **Separate Contracts / Abstractions project** | Ports in their own assembly | Useful when Application would otherwise pull in heavy dependencies. Ours is small and has none; extra project, no gain. (Integration *contracts* between contexts are different and did get their own project: [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md).) |

### Trade-offs
- **Project count**: Eight projects for a health check looked absurd. The cost is mostly navigation and solution load time; it is paid early so the Ordering phase does not need a restructure.
- **Single-project upside we give up**: trivial navigation, one `.csproj`, no reference management, faster full builds.
- **Public by necessity**: types used across projects must be `public` (or use `InternalsVisibleTo`), which makes the *intent* of "this is internal to the layer" depend on conventions. We keep adapters (for example `DatabaseProbe`) `internal` where nobody outside needs them.
- **Inner layers carry no DI helper**: Application has no dependency on a DI container, so its services are registered in the composition root ([Program.cs](../../src/Ordering.Api/Program.cs)). A little repetition for a lot of independence (see [ADR-0002](../08-decision-records/adr-0002-clean-architecture-solution-layout.md)).

### Common mistakes
- Adding a `ProjectReference` from Domain or Application to Infrastructure "temporarily" to make something compile. The reference tests exist precisely for this.
- Creating a `Shared` / `Common` / `Core` project and referencing it from everything.
- Adding the Api's reference to Infrastructure and then treating that as licence to use `DbContext` inside endpoints. The Api references Infrastructure *only* to call its registration extensions.
- Putting test helpers in production assemblies.
- Referencing Infrastructure from the unit test projects, which turns unit tests into slow integration tests.

## Related documents

[Clean Architecture overview](clean-architecture-overview.md) · [Bounded-context integration: Ordering talks to Inventory](../07-integration/bounded-context-integration.md) · [ADR-0015](../08-decision-records/adr-0015-one-shared-contracts-project.md) · [Architecture tests](architecture-tests.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
