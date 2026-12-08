using NetArchTest.Rules;
using Ordering.Architecture.Tests.Fixtures;
using Ordering.Architecture.Tests.Fixtures.Endpoints;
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

    [Fact]
    public void Contract_rule_flags_dtos_commands_and_integration_events_that_expose_domain_types_but_not_primitive_ones()
    {
        var violations = ApplicationRules.ContractTypesExposingDomainTypes(
            [typeof(BadOrderDto), typeof(BadCommand), typeof(BadIntegrationEvent), typeof(GoodOrderDto), typeof(GoodCommand)]);

        violations.Should().Contain(message => message.StartsWith(typeof(BadOrderDto).FullName!, StringComparison.Ordinal) && message.Contains("Money", StringComparison.Ordinal));
        violations.Should().Contain(message => message.StartsWith(typeof(BadOrderDto).FullName!, StringComparison.Ordinal) && message.Contains("OrderId", StringComparison.Ordinal),
            "ids hidden inside a generic argument must be found too");
        violations.Should().Contain(message => message.StartsWith(typeof(BadCommand).FullName!, StringComparison.Ordinal));
        violations.Should().Contain(message => message.StartsWith(typeof(BadIntegrationEvent).FullName!, StringComparison.Ordinal));
        violations.Should().NotContain(message => message.Contains("Good", StringComparison.Ordinal));
    }

    [Fact]
    public void Contract_rule_inspects_the_real_application_contracts()
    {
        ProductionAssemblies.Application.GetTypes().Where(ApplicationRules.IsContractType).Should().HaveCountGreaterThan(10,
            "otherwise the contract rule would pass vacuously");
    }

    [Fact]
    public void Query_handler_rule_flags_a_handler_that_depends_on_a_domain_repository_and_not_a_clean_one()
    {
        var violations = ApplicationRules.QueryHandlersDependingOnTheDomain([typeof(BadQueryHandler), typeof(GoodQueryHandler)]);

        violations.Should().NotBeEmpty()
            .And.OnlyContain(message => message.StartsWith(typeof(BadQueryHandler).FullName!, StringComparison.Ordinal))
            .And.Contain(message => message.Contains(nameof(Ordering.Domain.Orders.IOrderRepository), StringComparison.Ordinal));
    }

    [Fact]
    public void Query_handler_rule_inspects_the_real_query_handlers()
    {
        ProductionAssemblies.Application.GetTypes()
            .Where(type => type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Ordering.Application.Messaging.IQueryHandler<,>)))
            .Should().HaveCountGreaterThanOrEqualTo(2, "otherwise the query-handler rule would pass vacuously");
    }

    [Fact]
    public void Queryable_rule_flags_methods_properties_and_task_wrapped_queryables_but_not_results()
    {
        var violations = InfrastructureRules.PublicMembersExposingQueryable([typeof(BadQueryableAdapter), typeof(GoodResultAdapter)]);

        violations.Should().HaveCount(3)
            .And.OnlyContain(message => message.Contains(nameof(BadQueryableAdapter), StringComparison.Ordinal));
    }

    [Fact]
    public void Queryable_rule_inspects_the_real_infrastructure_adapters()
    {
        ProductionAssemblies.Infrastructure.GetTypes()
            .Where(type => type.IsPublic && (type.Name.EndsWith("Repository", StringComparison.Ordinal)))
            .Should().HaveCountGreaterThanOrEqualTo(3, "otherwise the IQueryable rule would pass vacuously");
    }

    [Fact]
    public void Provider_marker_rule_flags_a_file_with_an_unmarked_type_and_accepts_a_marked_one()
    {
        const string unmarked = "namespace X;\n\ninternal sealed class SqliteThing\n{\n}\n";
        var marked = $"namespace X;\n\n{InfrastructureRules.ProviderMarker}\ninternal sealed class SqliteThing\n{{\n}}\n";
        var oneOfTwoMarked = $"{InfrastructureRules.ProviderMarker}\ninternal sealed class A;\n\ninternal sealed class B;\n";

        InfrastructureRules.ProviderSpecificFilesWithoutMarker([("unmarked.cs", unmarked), ("marked.cs", marked), ("partial.cs", oneOfTwoMarked)])
            .Should().HaveCount(2)
            .And.Contain(message => message.StartsWith("unmarked.cs", StringComparison.Ordinal))
            .And.Contain(message => message.StartsWith("partial.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void Endpoint_signature_rule_flags_domain_types_in_parameters_returns_and_properties_but_not_primitives()
    {
        var violations = ApiRules.MembersUsingDomainTypes([typeof(BadFatEndpoint), typeof(GoodThinEndpoint)]);

        violations.Should().OnlyContain(message => message.Contains(nameof(BadFatEndpoint), StringComparison.Ordinal));
        violations.Should().Contain(message => message.Contains(".Handle uses the Domain type Ordering.Domain.Orders.Order", StringComparison.Ordinal))
            .And.Contain(message => message.Contains("OrderId", StringComparison.Ordinal))
            .And.Contain(message => message.Contains("IOrderRepository", StringComparison.Ordinal))
            .And.Contain(message => message.Contains("OrderStatus", StringComparison.Ordinal));
    }

    [Fact]
    public void Endpoint_dependency_rule_flags_an_endpoint_that_touches_EfCore_and_repositories()
    {
        var violations = Violations.Of(
            Types.InAssembly(TestAssembly)
                .That().ResideInNamespace(typeof(BadFatEndpoint).Namespace!)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForEndpoints));

        violations.Should().Contain(typeof(BadFatEndpoint).FullName!);
        violations.Should().NotContain(typeof(GoodThinEndpoint).FullName!);
    }
}
