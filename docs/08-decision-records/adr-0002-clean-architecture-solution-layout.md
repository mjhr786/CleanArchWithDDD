# ADR-0002: Clean Architecture solution layout, composition root, and SQLite isolation convention

**Status:** Accepted

Related: [clean-architecture-overview.md](../02-architecture/clean-architecture-overview.md), [solution-structure.md](../02-architecture/solution-structure.md), [architecture-tests.md](../02-architecture/architecture-tests.md), [ADR-0001](adr-0001-sqlite-instead-of-postgres.md).

## Context

The strategic design ([01-strategic-design](../01-strategic-design/how-to-read-this-section.md)) is done, and [CLAUDE.md](../../CLAUDE.md) left several structural questions open for this phase:

1. How many projects, and what may reference what?
2. Where does provider-specific (SQLite) code live, and how is "clearly marked" defined?
3. Who registers services, given that Domain has no dependencies and Application should not know about a DI container?
4. How does configuration reach Infrastructure without Infrastructure knowing about ASP.NET?
5. How do integration tests swap the file database for the in-memory one required by ADR-0001?

## Decision

1. **Four source projects** (Domain, Application, Infrastructure, Api) and four test projects, with the reference graph in [solution-structure.md](../02-architecture/solution-structure.md). Domain has no references and no packages.
2. **Convention for provider-specific code:** everything that exists only because the database is SQLite lives in the namespace `Ordering.Infrastructure.Persistence.SqliteSpecific` (folder of the same name). Today that is [SqliteProviderSetup.cs](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs). The planned decimal value converter and application-managed concurrency token go there too. [ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) fail if SQLite is used anywhere else.
3. **The Api is the composition root.** Infrastructure exposes [`AddInfrastructure`](../../src/Ordering.Infrastructure/DependencyInjection.cs). Application services are registered **explicitly in [Program.cs](../../src/Ordering.Api/Program.cs)**, because the Application project has no reference to a DI abstraction package.
4. **Configuration is read by the Api only.** It binds [PersistenceOptions](../../src/Ordering.Infrastructure/PersistenceOptions.cs) from the `Persistence` section of [appsettings.json](../../src/Ordering.Api/appsettings.json), resolves the relative `DatabasePath` against the content root, and passes a plain `string` to Infrastructure. The key is `DatabasePath`, not `SqlitePath`: renaming configuration is part of a provider swap we want to avoid.
5. **Integration test host:** [OrderingApiFactory](../../tests/Ordering.Api.IntegrationTests/OrderingApiFactory.cs) holds one open in-memory SQLite connection for its lifetime and replaces the `DbContext` registrations with ones that use it. It removes the EF registrations by matching on the context type as a generic argument, which avoids touching EF's internal API.
6. **Schema creation uses `EnsureCreated`** ([`InitializeDatabaseAsync`](../../src/Ordering.Infrastructure/DependencyInjection.cs)), as a teaching shortcut. *Update (Infrastructure phase): it is now opt-in via `Persistence:ApplyOnStartup` and runs in Development only; see [ADR-0011](adr-0011-outbox-version-token-and-sqlite-storage.md).*
7. **First use case: health**, deliberately routed through a port ([IDatabaseProbe](../../src/Ordering.Application/Abstractions/IDatabaseProbe.cs)) so the dependency inversion is visible in real code before any Ordering logic exists.

## Why

- Project references make forbidden dependencies uncompilable; tests cover what the compiler cannot ([architecture-tests.md](../02-architecture/architecture-tests.md)).
- A namespace is easy to mark, to search for, and to test. When the provider changes, the diff is "replace this namespace".
- Keeping the DI container out of Application means Application has **zero packages**, which is checkable ([ProjectReferenceTests](../../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs)).
- Having only the Api read configuration keeps Infrastructure free of ASP.NET and makes Infrastructure callable from other hosts (a worker, a migration tool).
- Resolving relative paths against the content root makes `dotnet run` behave the same from any folder.
- The test factory exercises the real composition root and real EF/SQLite behaviour, not a fake.

## Alternatives considered

| Topic | Alternative | Why not |
|---|---|---|
| Structure | Single project with folders | See [solution-structure.md](../02-architecture/solution-structure.md). |
| SQLite marker | A custom attribute (`[ProviderSpecific]`) on classes | Needs a type that lives somewhere shared; easy to forget; harder to scan than a namespace. |
| SQLite marker | Separate project *Ordering.Infrastructure.Sqlite* | The cleanest isolation (a swap becomes a project swap). Rejected for now: one more project, and Infrastructure's provider-neutral code would need to reference it or be reversed. A natural upgrade if a second provider ever appears. |
| Service registration | `AddApplication(this IServiceCollection)` in Application | Requires `Microsoft.Extensions.DependencyInjection.Abstractions` in Application, a package not on the allowed list. Revisit with the user if the registration list grows. |
| Service registration | Scan assemblies and auto-register by convention | Hides what is wired; the project prefers visible mechanics (same reason as no MediatR). |
| Configuration | `IOptions<PersistenceOptions>` injected into Infrastructure | Pulls the Options/Configuration abstractions into Infrastructure. Acceptable later; unnecessary for one setting. |
| Test database | Per-test file database in a temp folder | Slower, leaves files behind, and differs from the in-memory approach decided in ADR-0001. |
| Test database | Subclassing the Api's startup to take an options callback | Adds a test-only seam to production code. |
| Schema creation | EF Core migrations now | Limited `ALTER TABLE` in SQLite makes migrations awkward, and there is no schema yet. Production uses migrations (see ADR-0001). |

## Trade-offs

- Registering Application services in the Api means the Api lists Application types. It is a few lines now; it grows with each use case. Deliberate, visible, and cheap to change.
- A namespace marker is convention plus tests, not a compiler boundary.
- `EnsureCreated` cannot evolve a schema. It must be replaced before any data matters.
- Matching EF registrations by generic argument in the test factory is slightly clever; if EF changes how it registers options, the test will fail loudly (the health test hits the database).
- `InitializeDatabaseAsync` runs `EnsureCreated` against whatever database is registered, so tests and production share the startup path, which is what we want.

## What would change in production

- EF Core migrations applied from the deployment pipeline, not at application start.
- Health checks split into liveness and readiness, using the ASP.NET health-check framework, with separate probes.
- Options validated at start-up (fail fast on a missing path).
- A dedicated provider project once a second provider is real.
- A secrets/config provider instead of a plain file for connection details.

## Common mistakes

- Registering the database in Application ("it only needs one line").
- Reading `IConfiguration` inside Infrastructure classes, so they only run inside ASP.NET.
- Resolving the database path against the *current directory*, so the app creates a second database when started from another folder.
- Creating the database folder at registration time instead of when the context is first created. The test host would then write to disk even though it replaces the database ([SqliteProviderSetup](../../src/Ordering.Infrastructure/Persistence/SqliteSpecific/SqliteProviderSetup.cs) does it lazily on purpose).
- Using `Data Source=:memory:` with a new connection per `DbContext` (the database disappears between calls). The factory shares one open connection.
- Adding "SQLite" to the *name* of settings, interfaces or ports. Ports are named for what the application needs (`IDatabaseProbe`), never for the technology.

## Related documents

[Solution structure](../02-architecture/solution-structure.md) · [Architecture tests](../02-architecture/architecture-tests.md) · [Clean Architecture overview](../02-architecture/clean-architecture-overview.md) · [ADR-0001](adr-0001-sqlite-instead-of-postgres.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
