using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// CLAUDE.md: "Domain and Application have zero knowledge of SQLite; provider-specific code lives only in
/// Infrastructure, in clearly marked classes." The marked place is the SqliteSpecific namespace (ADR-0002).
/// </summary>
public class ProviderIsolationTests
{
    [Fact]
    public void Domain_does_not_use_the_sqlite_provider()
    {
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.Domain, allowedNamespace: null)
            .Should().BeEmpty();
    }

    [Fact]
    public void Application_does_not_use_the_sqlite_provider()
    {
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.Application, allowedNamespace: null)
            .Should().BeEmpty();
    }

    [Fact]
    public void Api_does_not_use_the_sqlite_provider()
    {
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.Api, allowedNamespace: null)
            .Should().BeEmpty();
    }

    [Fact]
    public void Infrastructure_uses_the_sqlite_provider_only_inside_SqliteSpecific()
    {
        ProviderUsageScanner.TypesUsingSqliteOutside(
                ProductionAssemblies.Infrastructure,
                ProductionAssemblies.SqliteSpecificNamespace)
            .Should().BeEmpty("provider-specific code must stay in the clearly marked namespace");
    }

    [Fact]
    public void The_marked_namespace_really_contains_the_provider_code()
    {
        // Guards against a scanner that finds nothing anywhere.
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.Infrastructure, allowedNamespace: null)
            .Should().Contain(name => name.StartsWith(ProductionAssemblies.SqliteSpecificNamespace, StringComparison.Ordinal));
    }
}
