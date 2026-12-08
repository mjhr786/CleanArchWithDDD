# ADR-0003: Test stack versions (FluentAssertions 7.x, xUnit v2)

**Status:** Accepted and confirmed by the project owner (FluentAssertions stays on 7.x).

## Context

[CLAUDE.md](../../CLAUDE.md) lists xUnit, FluentAssertions and NetArchTest as the test stack, with no versions, and says we avoid libraries for licensing reasons (the MediatR/AutoMapper rule). The newest FluentAssertions on NuGet is 8.x. When choosing versions for [Directory.Packages.props](../../Directory.Packages.props):

- `FluentAssertions` 7.2.0 declares the license as the SPDX expression `Apache-2.0`.
- `FluentAssertions` 8.0.0 and later (checked 8.0.0 and 8.11.0) declare a **custom license file** (Xceed's terms) instead of an SPDX expression.

I did not read the full 8.x license text, so I treat it only as "no longer plain Apache-2.0".

## Decision

- Pin **FluentAssertions 7.2.0** (the last Apache-2.0 line).
- Use **xUnit v2** (`xunit` 2.9.3 with `xunit.runner.visualstudio` 3.1.5 and `Microsoft.NET.Test.Sdk` 18.12.0).
- Use **NetArchTest.Rules 1.3.2** and **Microsoft.AspNetCore.Mvc.Testing / EF Core SQLite 10.0.15** (matching the .NET 10 LTS line; the 11.x packages target .NET 11).
- Record the reason next to the pin in `Directory.Packages.props` so nobody "upgrades" it by reflex.

## Why

- It honours the project's licensing posture without changing the agreed dependency list: the *library* is the same; only the *version* is chosen deliberately.
- xUnit v2 is the stable, widely documented line and works with the standard `dotnet test` flow on .NET 10 with the pinned runner.
- Staying on the .NET 10 LTS package line keeps framework and package versions aligned.

## Alternatives considered

- **FluentAssertions 8.x:** newest features, but a different licence; adopting it should be your explicit call.
- **xUnit built-in `Assert` only:** zero licence questions and fewer dependencies, but more verbose assertions and weaker failure messages, which matter in a teaching repo.
- **Shouldly / AwesomeAssertions** (community fork of FluentAssertions 7): possible replacements, but they are new dependencies; the rule is to ask first.
- **xUnit v3:** the current generation with a different package layout. Not needed yet; a clean upgrade path for later.

## Trade-offs

- 7.x will not receive new features, and eventually not fixes. Moving off it later means either a licence decision or switching to a fork.
- Pinning means someone must consciously upgrade the stack.
- Mixed generations: xUnit v2 with a v3-era runner line (3.x) is supported, but when upgrading, change the packages together.

## Common mistakes

- Letting Dependabot, an IDE quick-fix, or `dotnet add package` pull `FluentAssertions` to the latest version. With central package management the version lives in one file; review that file's diff.
- Putting `Version="..."` in a `.csproj`: with central package management that is a build error (NU1008), by design.
- Assuming a package's license from memory. Check the `.nuspec` or the package page when adding or upgrading.

## Resolution

The owner confirmed: **keep FluentAssertions 7.x** (7.2.0, Apache-2.0). Do not upgrade to 8.x without a new decision and a licence review.

## Related documents

[Cheat sheet](../10-cheat-sheet.md) · [Docs index](../README.md) · [ADR index](README.md)
