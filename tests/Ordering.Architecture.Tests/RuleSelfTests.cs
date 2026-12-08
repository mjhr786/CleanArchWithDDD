using NetArchTest.Rules;
using Ordering.Architecture.Tests.Fixtures;
using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// "Who tests the tests?" Each rule is run against a deliberately wrong type in Fixtures/ and must
/// FAIL on it, and must stay quiet on a correct one. If a rule silently stops detecting anything,
/// these tests go red.
/// </summary>
public class RuleSelfTests
{
    private static readonly System.Reflection.Assembly TestAssembly = typeof(BadEntity).Assembly;

    [Fact]
    public void Public_setter_rule_flags_set_and_init_but_not_private_setters()
    {
        var violations = DomainModelRules.PublicSetters([typeof(BadEntity), typeof(GoodAggregate)]);

        violations.Should().HaveCount(2)
            .And.OnlyContain(message => message.Contains(nameof(BadEntity), StringComparison.Ordinal));
    }

    [Fact]
    public void Public_field_rule_flags_public_fields()
    {
        DomainModelRules.PublicFields([typeof(BadEntity), typeof(GoodAggregate)])
            .Should().ContainSingle().Which.Should().Contain(nameof(BadEntity.PublicField));
    }

    [Fact]
    public void Mutable_collection_rule_flags_list_ilist_array_dictionary_and_method_returns_but_not_read_only_views()
    {
        var violations = DomainModelRules.MutableCollectionExposure([typeof(BadAggregate), typeof(GoodAggregate)]);

        violations.Should().HaveCount(5)
            .And.OnlyContain(message => message.Contains(nameof(BadAggregate), StringComparison.Ordinal));
    }

    [Fact]
    public void Dependency_rule_flags_a_type_that_uses_EfCore()
    {
        var violations = Violations.Of(
            Types.InAssembly(TestAssembly)
                .That().ResideInNamespace(typeof(BadEntity).Namespace!)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForDomain));

        violations.Should().Contain(typeof(DomainTypeUsingEfCore).FullName!);
        violations.Should().NotContain(typeof(GoodAggregate).FullName!);
    }

    [Fact]
    public void Dependency_rule_flags_a_type_that_uses_AspNet()
    {
        var violations = Violations.Of(
            Types.InAssembly(TestAssembly)
                .That().ResideInNamespace(typeof(BadEntity).Namespace!)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForDomain));

        violations.Should().Contain(typeof(DomainTypeUsingAspNet).FullName!);
    }

    [Fact]
    public void Event_placement_rule_flags_events_outside_an_Events_namespace()
    {
        var violations = Violations.Of(
            Types.InAssembly(TestAssembly)
                .That().ImplementInterface(typeof(Ordering.Domain.Abstractions.IDomainEvent)).And().AreClasses()
                .Should().ResideInNamespaceContaining(".Events"));

        violations.Should().Contain(typeof(BadlyPlacedEvent).FullName!);
        violations.Should().NotContain(typeof(Fixtures.Events.WellPlacedEvent).FullName!);
    }

    [Fact]
    public void Namespace_rule_flags_types_outside_the_expected_namespace()
    {
        NamespaceRules.TypesOutside(TestAssembly, ProductionAssemblies.DomainNamespace)
            .Should().Contain(typeof(BadEntity).FullName!);
    }

    [Fact]
    public void Provider_scanner_sees_the_UseSqlite_extension_that_a_namespace_rule_would_miss()
    {
        // The extension lives in namespace Microsoft.EntityFrameworkCore, not a Sqlite namespace...
        Violations.Of(
                Types.InAssembly(TestAssembly)
                    .That().HaveName(nameof(TypeUsingSqliteExtension))
                    .Should().NotHaveDependencyOnAny(ForbiddenDependencies.SqliteDriver))
            .Should().BeEmpty("a namespace-based rule cannot see UseSqlite()");

        // ...but the assembly-based scanner does.
        ProviderUsageScanner.TypesUsingSqliteOutside(TestAssembly, allowedNamespace: null)
            .Should().Contain(typeof(TypeUsingSqliteExtension).FullName!);
    }

    [Fact]
    public void Repository_rule_flags_a_repository_class_in_the_domain()
    {
        RepositoryRules.RepositoriesThatAreNotInterfaces(TestAssembly, typeof(BadRepository).Namespace)
            .Should().ContainSingle().Which.Should().Be(typeof(BadRepository).FullName);
    }

    [Fact]
    public void Repository_rule_inspects_the_real_domain_repositories()
    {
        Types.InAssembly(ProductionAssemblies.Domain).That().HaveNameEndingWith("Repository").GetTypes()
            .Should().NotBeEmpty("otherwise the repository rule would pass vacuously");
    }
}
