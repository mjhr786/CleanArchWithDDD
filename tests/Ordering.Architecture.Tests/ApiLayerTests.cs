using NetArchTest.Rules;
using Ordering.Api.Endpoints;
using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// The presentation layer stays thin (docs/06-presentation/thin-endpoints-fat-domain.md): an endpoint translates HTTP to a
/// command or query and the Result back to HTTP. It never reaches the database, a repository, or the Domain model.
/// </summary>
public class ApiLayerTests
{
    private const string EndpointNamespace = "Ordering.Api.Endpoints";
    private const string ContractNamespace = "Ordering.Api.Contracts";

    private static IEnumerable<Type> TypesIn(string ns) =>
        ProductionAssemblies.Api.GetTypes().Where(type => type.Namespace?.StartsWith(ns, StringComparison.Ordinal) == true);

    [Fact]
    public void There_is_one_endpoint_class_per_feature_and_all_of_them_implement_IEndpoint()
    {
        var endpoints = TypesIn(EndpointNamespace).Where(type => type.IsAssignableTo(typeof(IEndpoint)) && type is { IsClass: true, IsAbstract: false }).ToList();

        endpoints.Should().HaveCountGreaterThanOrEqualTo(11, "otherwise the endpoint rules below would pass vacuously");
        endpoints.Should().OnlyContain(type => type.IsSealed && !type.IsPublic, "an endpoint is an internal, sealed detail of the Api");
    }

    [Fact]
    public void Endpoint_and_contract_signatures_use_no_Domain_types()
    {
        var violations = ApiRules.MembersUsingDomainTypes(TypesIn(EndpointNamespace).Concat(TypesIn(ContractNamespace)));

        violations.Should().BeEmpty("endpoints and contracts speak HTTP and Application commands/queries, never the Domain model");
    }

    [Fact]
    public void Endpoints_do_not_reference_the_database_repositories_ports_or_Infrastructure()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Api)
                .That().ResideInNamespaceStartingWith(EndpointNamespace)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForEndpoints));

        violations.Should().BeEmpty();
    }

    [Fact]
    public void Contracts_do_not_depend_on_the_Domain()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Api)
                .That().ResideInNamespaceStartingWith(ContractNamespace)
                .Should().NotHaveDependencyOnAny(ProductionAssemblies.DomainNamespace));

        violations.Should().BeEmpty();
    }
}
