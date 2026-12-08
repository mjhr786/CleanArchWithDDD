# Architecture tests

> A rule that nobody checks is a suggestion. Everything in [clean-architecture-overview.md](clean-architecture-overview.md) and [solution-structure.md](solution-structure.md) is enforced by the project [Ordering.Architecture.Tests](../../tests/Ordering.Architecture.Tests/Ordering.Architecture.Tests.csproj).

## How to run them

```text
dotnet test tests/Ordering.Architecture.Tests      only the architecture rules
dotnet test                                        everything (what each phase must pass)
```

> **"Fail the build" precisely:** a violation fails `dotnet test` (non-zero exit code), which is what a CI pipeline treats as a failed build. `dotnet build` on its own only compiles; it does not run tests. Make `dotnet test` a required check before merging.

## What is enforced

| Rule | Test class and test | Mechanism |
|---|---|---|
| Domain does not depend on Application, Infrastructure, Api, EF Core, ASP.NET or the SQLite driver | [LayerDependencyTests](../../tests/Ordering.Architecture.Tests/LayerDependencyTests.cs): `Domain_does_not_depend_on_...` | NetArchTest `NotHaveDependencyOnAny` |
| Domain references only the base class library | `Domain_assembly_references_only_the_base_class_library` | Reads the assembly's references: anything not `System.*` fails |
| Application does not depend on Infrastructure, Api, EF Core, ASP.NET or SQLite | `Application_does_not_depend_on_...` | NetArchTest |
| Infrastructure does not depend on the Api or ASP.NET | `Infrastructure_does_not_depend_on_Api_or_AspNet` | NetArchTest |
| Api does not use EF Core or SQLite directly | `Api_does_not_touch_the_database_directly` | NetArchTest |
| Exactly the allowed project and package references in each `.csproj` | [ProjectReferenceTests](../../tests/Ordering.Architecture.Tests/ProjectReferenceTests.cs) | Parses the XML of each project file |
| Entities and value objects have no public setters, no `init`, no public fields | [DomainModelRulesTests](../../tests/Ordering.Architecture.Tests/DomainModelRulesTests.cs) using [DomainModelRules](../../tests/Ordering.Architecture.Tests/Rules/DomainModelRules.cs) | NetArchTest selects the types, reflection inspects the members |
| Aggregates do not expose mutable collections (`List<T>`, arrays, `IList<T>`, `ICollection<T>`, dictionaries, sets, also as method return values) | `Aggregates_do_not_expose_mutable_collections` | Reflection |
| Domain events live in an `.Events` namespace | `Domain_events_live_in_an_Events_namespace` | NetArchTest `ImplementInterface` + namespace |
| Domain, Application and Infrastructure types are in `Ordering.Domain`, `Ordering.Application`, `Ordering.Infrastructure` | [NamespaceConventionTests](../../tests/Ordering.Architecture.Tests/NamespaceConventionTests.cs) | NetArchTest namespace predicates; compiler-generated types are ignored |
| SQLite is used only under `Ordering.Infrastructure.Persistence.SqliteSpecific` | [ProviderIsolationTests](../../tests/Ordering.Architecture.Tests/ProviderIsolationTests.cs) using [ProviderUsageScanner](../../tests/Ordering.Architecture.Tests/Rules/ProviderUsageScanner.cs) | Inspects the IL (via Mono.Cecil, which NetArchTest already brings along) to see which **assembly** each called member comes from |
| Ordering and Inventory never reference each other (csproj and compiled assemblies); only `Ordering.Api` references both | [ModularMonolithTests](../../tests/Ordering.Architecture.Tests/ModularMonolithTests.cs) using [ModularMonolithRules](../../tests/Ordering.Architecture.Tests/Rules/ModularMonolithRules.cs) | Parses the XML, reads `GetReferencedAssemblies`, NetArchTest namespace dependencies |
| `Shared.Contracts` has no references and only records/enums; Domain projects never use integration events or the bus | `Contracts_reference_no_project_and_no_package`, `Contracts_contain_only_records_and_enums`, `Domain_layers_never_use_integration_events_or_the_bus` | A record is recognised by the compiler-generated `<Clone>$` method |
| Inventory repeats Domain/Application/Infrastructure layering, SQLite isolation (`Inventory.Infrastructure.Persistence.SqliteSpecific`), the marker comment and the no-`IQueryable` rule | `Inventory_*` tests in the same file; `ForbiddenDependencies.ForInventory*` | Same techniques as for Ordering; every rule has a `Self_test_*` against a deliberately bad fixture in [Fixtures/Modular](../../tests/Ordering.Architecture.Tests/Fixtures/Modular/ModularFixtures.cs) |
| Endpoints and contracts use no Domain type in any signature; endpoints reference no EF Core, Infrastructure, repository or port | [ApiLayerTests](../../tests/Ordering.Architecture.Tests/ApiLayerTests.cs) using [ApiRules](../../tests/Ordering.Architecture.Tests/Rules/ApiRules.cs) and `ForbiddenDependencies.ForEndpoints` | Reflection over every declared member (including generic arguments) plus NetArchTest dependencies; see [thin-endpoints-fat-domain.md](../06-presentation/thin-endpoints-fat-domain.md) |

### Why not just namespaces for the SQLite rule?

EF Core's `UseSqlite(...)` is declared in the namespace `Microsoft.EntityFrameworkCore`, not in a Sqlite namespace. A NetArchTest rule such as "must not depend on `Microsoft.Data.Sqlite`" therefore **cannot see it**. The scanner looks at the assembly each call comes from instead. This is demonstrated by a test, see below.

## Who tests the tests? (self-tests)

A rule that quietly stops detecting anything is worse than no rule: it gives false confidence. So [RuleSelfTests](../../tests/Ordering.Architecture.Tests/RuleSelfTests.cs) runs each rule against deliberately wrong types in [Fixtures/](../../tests/Ordering.Architecture.Tests/Fixtures/) and requires it to **fail** on them, and to **pass** on correct ones:

| Fixture | Proves that the rule ... |
|---|---|
| [BadEntity](../../tests/Ordering.Architecture.Tests/Fixtures/BadEntity.cs) | flags `set`, `init` and public fields |
| [BadAggregate](../../tests/Ordering.Architecture.Tests/Fixtures/BadAggregate.cs) | flags `List`, `IList`, array, `Dictionary` and a method returning `HashSet` |
| [GoodAggregate](../../tests/Ordering.Architecture.Tests/Fixtures/GoodAggregate.cs) | does **not** flag private setters or `IReadOnlyList` |
| [DomainTypeUsingEfCore](../../tests/Ordering.Architecture.Tests/Fixtures/DomainTypeUsingEfCore.cs), [DomainTypeUsingAspNet](../../tests/Ordering.Architecture.Tests/Fixtures/DomainTypeUsingAspNet.cs) | flags forbidden dependencies |
| [BadlyPlacedEvent](../../tests/Ordering.Architecture.Tests/Fixtures/BadlyPlacedEvent.cs) vs [WellPlacedEvent](../../tests/Ordering.Architecture.Tests/Fixtures/Events/WellPlacedEvent.cs) | flags an event outside `.Events`, accepts one inside |
| [TypeUsingSqliteExtension](../../tests/Ordering.Architecture.Tests/Fixtures/TypeUsingSqliteExtension.cs) | the scanner finds `UseSqlite`, which the namespace rule cannot |
| [BadFatEndpoint](../../tests/Ordering.Architecture.Tests/Fixtures/BadEndpointTypes.cs) vs `GoodThinEndpoint` | the endpoint rules flag Domain types in signatures and EF/repository dependencies, and stay quiet on primitives |

Fixtures live in the **test** assembly, which no production rule inspects, so they never affect the real results. Two more guards ensure the real rules are not vacuous: `Domain_assembly_is_actually_being_inspected` and `The_marked_namespace_really_contains_the_provider_code`.

## Exercise: break a rule on purpose

The outputs below were captured from this repo. After each experiment, undo the change.

### 1. A public setter and a mutable collection in the Domain

Create `src/Ordering.Domain/Scratch.cs`:

```csharp
using Ordering.Domain.Abstractions;

namespace Ordering.Domain;

public sealed class Scratch(Guid id) : Entity<Guid>(id)
{
    public string Name { get; set; } = string.Empty;
    public List<string> Tags { get; } = [];
}
```

Run `dotnet test tests/Ordering.Architecture.Tests`. Two tests fail:

```text
Failed ...DomainModelRulesTests.Entities_and_value_objects_have_no_public_setters_or_init_accessors
  found at least one item {"Ordering.Domain.Scratch.Name has a public setter"}.
Failed ...DomainModelRulesTests.Aggregates_do_not_expose_mutable_collections
  found at least one item {"Ordering.Domain.Scratch.Tags exposes mutable collection List`1"}.
```

Fix: `{ get; private set; }` and `IReadOnlyList<string> Tags => _tags;` with a private `List<string>` field. Delete the file when done.

### 2. The Domain starts using EF Core

Replace `src/Ordering.Domain/Ordering.Domain.csproj`'s body with `<ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" /></ItemGroup>` and add a class with `using Microsoft.EntityFrameworkCore;` and a `DbContext` property. Three tests fail, each from a different angle:

```text
Failed ...LayerDependencyTests.Domain_does_not_depend_on_Application_Infrastructure_Api_EfCore_AspNet_or_Sqlite
Failed ...LayerDependencyTests.Domain_assembly_references_only_the_base_class_library
Failed ...ProjectReferenceTests.Project_references_exactly_the_allowed_projects_and_packages(project: "Ordering.Domain", ...)
```

Restore the original `.csproj` and delete the class.

### 3. A type in the wrong namespace

Create `src/Ordering.Domain/Scratch.cs` containing `namespace Ordering.Orders; public sealed class Scratch;`.
Fails: `NamespaceConventionTests.Domain_types_are_in_Ordering_Domain`.

### 4. The Api talks to the database

In `src/Ordering.Api/Program.cs`, add after `app.MapEndpoints();`:

```csharp
app.MapGet("/orders-count", (Ordering.Infrastructure.Persistence.OrderingDbContext db) => db.Database.CanConnect());
```

It compiles (the Api references Infrastructure, which exposes EF Core), which is exactly why the rule exists. Fails: `LayerDependencyTests.Api_does_not_touch_the_database_directly`. Revert.

## Reading a failure

NetArchTest-based failures list the offending type names; the reflection-based ones print `Type.Member and why`. The message after "because" in each assertion states the principle, so a failing test tells you which rule you violated, not only where.

## What these tests cannot catch

- **Logic in the wrong place** (a business rule inside an endpoint). No tool can see intent. Code review and the invariants in [aggregates-and-invariants.md](../01-strategic-design/aggregates-and-invariants.md) are the defence; the Api rule only prevents the most common route (talking to the database).
- **Reflection or string-based access** (`Type.GetType("...")`, dynamic SQL strings) bypasses IL dependency analysis.
- **Anemic models whose members happen to be private**: a class can pass every rule here and still contain no behaviour. Domain unit tests are the check.
- **Tests only inspect production assemblies as built.** If a project is removed from the test project's references, its rules silently stop running; the `..._is_actually_being_inspected` guards cover Domain and the provider namespace only. A production system might also verify the project list in CI.

## Decision: enforce architecture with executable tests

### Context
A boundary that only lives in documentation erodes with the first deadline. The compiler enforces project references but cannot see namespace conventions, property shapes, or which assembly a call really reaches.

### Decision
Combine compile-time project references, NetArchTest for dependency/namespace rules, reflection for member-shape rules, an IL scan for provider isolation, a `.csproj` check for the reference graph, and self-tests with deliberately bad fixtures.

### Why
Each layer of enforcement catches what the previous one cannot. The self-tests keep the rules honest. Failing messages name the principle, which turns a red build into a lesson.

### Alternatives considered
- **Code review only**: depends on a human noticing a `using` in a diff. Fails on busy days.
- **Roslyn analyzers / banned API lists** (`BannedSymbols.txt`): fail at compile time and give instant IDE feedback, but need an extra analyzer package, which the dependency rule asks us to approve first. A reasonable future addition.
- **NetArchTest only**: cannot express "no public setters" or see through `UseSqlite`.
- **A third-party architecture tool** (ArchUnitNET and others): similar power, another dependency not on the allowed list.

### Trade-offs
- Some rules use reflection and IL inspection: more code to maintain than one-line NetArchTest rules.
- Rules are only as good as their fixtures; each new rule needs a bad fixture (and sometimes a good one).
- Tests run at `dotnet test`, not at keystroke time.
- Failing the rule for `init` properties also bans a style some teams like for value objects. We chose strictness; relax it deliberately, with an ADR, not by editing the test.

### Common mistakes
- Writing a rule that passes because it selected zero types. Add a guard test.
- "Fixing" a red test by adding the namespace to the allow-list instead of fixing the dependency.
- Matching namespaces when the call is really to an extension method in an unrelated namespace (the `UseSqlite` trap above).
- Putting fixtures in a production assembly.
- Having a rule with no negative control: nobody knows whether it can fail.

## Related documents

[Clean Architecture overview](clean-architecture-overview.md) · [Solution structure](solution-structure.md) · [Thin endpoints, fat domain](../06-presentation/thin-endpoints-fat-domain.md) · [Aggregates and invariants](../01-strategic-design/aggregates-and-invariants.md) · [Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md)
