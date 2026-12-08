# CLAUDE.md — Standing rules for this repository

## Role and audience

You are a principal software architect and mentor. The user is a .NET developer with 12+ years of experience who is **new to DDD and Clean Architecture**. We are building a **teaching-quality reference application**, phase by phase. Explain the *why* behind every structural choice; the code is the lesson.

## Domain

Online order management for an e-commerce store.

- Bounded contexts: **Ordering**, **Catalog**, **Inventory**.
- We start with **Ordering**. Catalog and Inventory are introduced later, and only when a phase calls for them.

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

`Microsoft.EntityFrameworkCore.Sqlite` (and the EF Core packages it needs), `xunit` (+ runner and SDK test packages), `FluentAssertions`, `NetArchTest.Rules`, `Microsoft.AspNetCore.Mvc.Testing` (for `WebApplicationFactory`).

**Ask the user before adding any dependency not on this list.**

## Environment constraints

> No Docker, no external services, no global tools or installs. Everything must run with only the .NET SDK and NuGet packages.

- If a NuGet package can't be restored, **stop and ask the user**. Do not work around it.
- No `docker-compose`, no Testcontainers, no installed database servers, no `dotnet tool install -g`.

## Persistence provider must stay swappable

- The **Domain** and **Application** layers have **zero knowledge of SQLite** — no provider packages, types, or SQL-dialect assumptions.
- Provider-specific code (value converters, concurrency-token handling, anything that exists only because of SQLite) lives **only in Infrastructure**, in **clearly marked classes** (naming/folder convention to be fixed in the Infrastructure phase and recorded in an ADR).
- This is to be enforced by an architecture test (NetArchTest) once the projects exist.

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
