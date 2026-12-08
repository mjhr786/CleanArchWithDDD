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

    [Fact]
    public void Every_type_in_SqliteSpecific_carries_the_PROVIDER_SPECIFIC_marker_comment()
    {
        var folder = Path.Combine(RepositoryLayout.Root, "src", "Ordering.Infrastructure", "Persistence", "SqliteSpecific");
        var files = Directory.GetFiles(folder, "*.cs").Select(path => (path, File.ReadAllText(path))).ToList();

        files.Should().NotBeEmpty("otherwise the marker rule would pass vacuously");
        InfrastructureRules.ProviderSpecificFilesWithoutMarker(files).Should().BeEmpty();
    }

    [Fact]
    public void Domain_and_Application_do_not_even_reference_EfCore_or_Sqlite_assemblies()
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.Data.Sqlite", "SQLitePCLRaw", "SQLitePCL"];

        foreach (var assembly in new[] { ProductionAssemblies.Domain, ProductionAssemblies.Application })
        {
            var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty);
            references.Should().NotContain(name => forbidden.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)),
                $"{assembly.GetName().Name} must be persistence-ignorant, so it cannot reference a persistence assembly");
        }
    }

    [Fact]
    public void Repositories_and_read_adapters_never_expose_IQueryable()
    {
        var types = ProductionAssemblies.Domain.GetTypes()
            .Concat(ProductionAssemblies.Application.GetTypes())
            .Concat(ProductionAssemblies.Infrastructure.GetTypes());

        InfrastructureRules.PublicMembersExposingQueryable(types).Should().BeEmpty();
    }
}
