# CLAUDE.md — Standing rules for this repository

## Role and audience

You are a principal software architect and mentor. The user is a .NET developer with 12+ years of experience who is **new to DDD and Clean Architecture**. We are building a **teaching-quality reference application**, phase by phase. Explain the *why* behind every structural choice; the code is the lesson.

## Domain

Online order management for an e-commerce store.

- Bounded contexts: **Ordering**, **Catalog**, **Inventory**.
- We started with **Ordering**; **Inventory** is the second context (a modular monolith, hosted inside `Ordering.Api`). Catalog is still only an anti-corruption stand-in and is introduced later, when a phase calls for it.

## Tech

- **.NET 10 (LTS)** / C# latest. Fall back to .NET 8 only if .NET 10 is unavailable. (Checked: SDK 10.0.303 is installed, so no fallback is needed.)
- `<Nullable>enable</Nullable>` and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` everywhere.
- **Central package management**: all versions live in `Directory.Packages.props`. Project files carry no versions.
- `.editorconfig` at the repo root, enforced at build time.
- **ASP.NET Core Minimal APIs** for the HTTP layer.
- **EF Core with SQLite** via `Microsoft.EntityFrameworkCore.Sqlite` (NuGet only). See [ADR-0001](docs/08-decision-records/adr-0001-sqlite-instead-of-postgres.md).
- **Tests**: xUnit, FluentAssertions, NetArchTest.
  - Integration tests use **SQLite in-memory with a shared open connection**, so the database lives for the test's duration. Use `WebApplicationFactory` where relevant.
- **No MediatR. No AutoMapper** (licensing and hidden magic). Write a small, explicit command/query dispatcher and manual mappings so the mechanics are visible.

### Allowed dependencies (closed list)

`Microsoft.EntityFrameworkCore.Sqlite` (and the EF Core packages it needs), `Microsoft.Extensions.Hosting.Abstractions` (for the outbox `BackgroundService`, added in the Infrastructure phase), `Asp.Versioning.Http` and `Microsoft.AspNetCore.OpenApi` (Api: URL versioning and the built-in OpenAPI document; no Swashbuckle), `Microsoft.Extensions.Diagnostics.HealthChecks` (Infrastructure health checks), `xunit` (+ runner and SDK test packages), `FluentAssertions`, `NetArchTest.Rules`, `Microsoft.AspNetCore.Mvc.Testing` (for `WebApplicationFactory`). Also pre-approved for later, only if needed: `Microsoft.EntityFrameworkCore.Design` (design-time only) and `Microsoft.Extensions.Http`; neither is used yet.

**Ask the user before adding any dependency not on this list.**

## Environment constraints

> No Docker, no external services, no global tools or installs. Everything must run with only the .NET SDK and NuGet packages.

- If a NuGet package can't be restored, **stop and ask the user**. Do not work around it.
- No `docker-compose`, no Testcontainers, no installed database servers, no `dotnet tool install -g`.

## Persistence provider must stay swappable

- The **Domain** and **Application** layers have **zero knowledge of SQLite** — no provider packages, types, or SQL-dialect assumptions.
- Provider-specific code (value converters, concurrency-token handling, anything that exists only because of SQLite) lives **only in Infrastructure**, in the namespace/folder **`Ordering.Infrastructure.Persistence.SqliteSpecific`** (convention fixed in [ADR-0002](docs/08-decision-records/adr-0002-clean-architecture-solution-layout.md)).
- Enforced by architecture tests (`ProviderIsolationTests`). Name ports and settings after what the application needs, never after the technology (`IDatabaseProbe`, `Persistence:DatabasePath`).

## Solution layout and commands

```text
src/    Ordering.Domain (no dependencies) <- Ordering.Application <- Ordering.Infrastructure <- Ordering.Api (composition root)
tests/  Ordering.Domain.UnitTests, Ordering.Application.UnitTests, Ordering.Infrastructure.IntegrationTests, Ordering.Architecture.Tests, Ordering.Api.IntegrationTests
        Inventory.Domain.UnitTests, Inventory.Application.UnitTests, Integration.Tests (cross-context saga scenarios), Docs.Tests

Second context (same layering, own database): Inventory.Domain <- Inventory.Application <- Inventory.Infrastructure
Shared:  Shared.Contracts (records/enums only, no references) <- Shared.Messaging (bus abstraction + in-memory bus)
```

- Dependency rule: dependencies point inwards only. Details: [docs/02-architecture](docs/02-architecture/clean-architecture-overview.md).
- Application has no DI-container reference; **services are registered in the Api's `Program.cs`**.
- Domain conventions: expected business failures return `Result` (exceptions only for programming errors, [ADR-0005](docs/08-decision-records/adr-0005-result-for-expected-failures-exceptions-for-bugs.md)); outside values (limit, time) are method arguments ([ADR-0004](docs/08-decision-records/adr-0004-outside-values-enter-as-arguments.md)); repository interfaces live in the Domain ([ADR-0006](docs/08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md)).
- Application conventions: one command/query = one handler returning `Result<T>` ([ADR-0007](docs/08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md)); handlers orchestrate, aggregates decide; decorator order lives only in `Pipelines`; queries use the read port and never load aggregates ([ADR-0008](docs/08-decision-records/adr-0008-reads-bypass-the-aggregate.md)); domain events are dispatched by the unit-of-work adapter **inside the save, before the commit**, and cross-context messages are separate primitive-only integration events ([ADR-0010](docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md), which supersedes part of [ADR-0009](docs/08-decision-records/adr-0009-domain-events-dispatched-after-commit.md)); domain-event handlers may only do work that rolls back (no broker or e-mail calls). Application uses `System.IServiceProvider` only; `AddApplication` in the Api does the registration.
- Infrastructure conventions ([ADR-0011](docs/08-decision-records/adr-0011-outbox-version-token-and-sqlite-storage.md)): one `IEntityTypeConfiguration` per entity, Domain stays free of EF (private constructors only, shadow properties for `Version`/`CreatedAt`); repositories return aggregates and never `IQueryable`; reads go through `ReadModel/` projections; integration events leave only through the transactional outbox (`IIntegrationEventPublisher` writes a row in the aggregate's transaction); concurrency conflicts surface as `ApplicationErrors.ConcurrencyConflict`, never as EF exceptions; the Catalog is reached only through `AntiCorruption/`. Every class in `SqliteSpecific` carries a `// PROVIDER-SPECIFIC (SQLite)` comment (architecture-tested). Synchronous `SaveChanges` is disabled.
- No EF migration is committed: there is no `dotnet-tools.json`, and tools outside the allowed list need approval. The schema is created by `EnsureCreated`, opt-in (`Persistence:ApplyOnStartup`) and Development only; the demo customer is inserted the same way (`Persistence:SeedDemoData`).
- Api conventions ([ADR-0012](docs/08-decision-records/adr-0012-error-mapping-and-problem-details.md), [ADR-0013](docs/08-decision-records/adr-0013-idempotency-keys-at-the-http-edge.md), [docs/06-presentation](docs/06-presentation/request-lifecycle.md)): one `IEndpoint` class per feature under `Endpoints/Orders`, handler = named `static` method that only binds, builds a command/query, calls the dispatcher and maps the `Result`; request/response contracts in `Contracts/` with hand-written mapping, never Domain types; **every** failure goes through `ErrorHttpMapping` + `ProblemFactory` (RFC 9457; a new `Error` code needs a row there AND in `docs/06-presentation/error-handling-and-problem-details.md`, a test enforces it); 409 = conflicts with current state, 422 = business rule; unexpected exceptions only via `GlobalExceptionHandler`; `Idempotency-Key` through `IdempotencyFilter`; liveness has no checks, readiness = database + outbox lag. Endpoints may not reference EF Core, Infrastructure, Domain aggregates or `Application.Abstractions` (`ApiLayerTests`).
- Modular-monolith conventions ([ADR-0014](docs/08-decision-records/adr-0014-all-or-nothing-stock-reservation.md), [ADR-0015](docs/08-decision-records/adr-0015-one-shared-contracts-project.md), [ADR-0016](docs/08-decision-records/adr-0016-orchestrated-saga-inbox-and-timeout.md), [docs/07-integration](docs/07-integration/bounded-context-integration.md)): Ordering.* and Inventory.* never reference each other; **only `Ordering.Api` (composition root) references both**, and the contexts share only `Shared.Contracts` (immutable records/enums, no dependencies, no domain types, never used in a Domain project) and `Shared.Messaging`. Messages leave through each context's own outbox and are consumed through its own **inbox** (message id = primary key, row written in the same transaction as the handling). The order flow is run by the explicit `OrderFulfillmentProcess` (persisted `OrderFulfillmentState`); a reservation is all-or-nothing in one transaction; messages may be duplicated, late or reordered, so every handler must converge. Each context has its own SQLite database and its own `SqliteSpecific` namespace. Tests drive the flow with explicit steps and a fake clock, never `Task.Delay`.
- Docs conventions are enforced by `Docs.Tests` ([docs/12-keeping-docs-honest.md](docs/12-keeping-docs-honest.md)): every relative link in the root README, CLAUDE.md and `docs/` must resolve; a double-bracket type reference or a back-ticked fully qualified `Ordering.`/`Inventory.`/`Shared.` name must exist in the compiled assemblies; names that do not exist (rejected alternatives, history) are written in *italics*, not backticks. Every doc ends with a "Related documents" section that links the [cheat sheet](docs/10-cheat-sheet.md). New ADRs also go into [docs/08-decision-records/README.md](docs/08-decision-records/README.md).
- Business logic never lives in the Api. Rules of one aggregate live in the aggregate.
- `dotnet build` and `dotnet test` from the repo root; `dotnet run --project src/Ordering.Api` serves `GET /health/live`, `GET /health/ready` and the OpenAPI document (`/openapi/v1.json`) on http://localhost:5080; scenarios to click through are in `src/Ordering.Api/requests/ordering.http`.
- FluentAssertions is **pinned to 7.x** (Apache-2.0) in `Directory.Packages.props`; do not upgrade without asking ([ADR-0003](docs/08-decision-records/adr-0003-test-stack-versions.md)).
- Every new architecture rule needs a deliberately bad fixture proving it can fail (see `RuleSelfTests`).

## Working agreement

1. **Work in phases.** At the end of each phase:
   - `dotnet build` must pass.
   - `dotnet test` must pass.
   - Summarize what changed.
2. **Document every architectural decision** in `/docs` as markdown with these sections: **Context, Decision, Why, Alternatives considered, Trade-offs, Common mistakes**. ADRs also include "What would change in production" where relevant.
3. **Docs reference real files and classes** in the repo using relative links — not generic theory. Verify links resolve before closing a phase. Don't link to files that don't exist yet.
4. **Prefer clarity over cleverness.** Keep code realistic but not over-engineered, and call out where a real production system would need more.
5. **Never skip tests for domain logic.**
6. **Ask before adding any dependency** not on the allowed list.

## Docs conventions

- Index: [docs/README.md](docs/README.md).
- ADRs: `docs/08-decision-records/adr-NNNN-short-slug.md`, numbered sequentially.
- Update the index whenever a doc is added.
