using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>Types must live in the namespace of the layer they belong to, so a namespace always tells the truth.</summary>
public class NamespaceConventionTests
{
    [Fact]
    public void Domain_types_are_in_Ordering_Domain()
    {
        NamespaceRules.TypesOutside(ProductionAssemblies.Domain, ProductionAssemblies.DomainNamespace)
            .Should().BeEmpty();
    }

    [Fact]
    public void Application_types_are_in_Ordering_Application()
    {
        NamespaceRules.TypesOutside(ProductionAssemblies.Application, ProductionAssemblies.ApplicationNamespace)
            .Should().BeEmpty();
    }

    [Fact]
    public void Infrastructure_types_are_in_Ordering_Infrastructure()
    {
        NamespaceRules.TypesOutside(ProductionAssemblies.Infrastructure, ProductionAssemblies.InfrastructureNamespace)
            .Should().BeEmpty();
    }

    [Fact]
    public void Domain_repositories_are_interfaces_only_implementations_belong_in_Infrastructure()
    {
        RepositoryRules.RepositoriesThatAreNotInterfaces(ProductionAssemblies.Domain).Should().BeEmpty();
    }

    [Fact]
    public void Application_contracts_commands_queries_dtos_integration_events_expose_no_domain_types()
    {
        ApplicationRules.ContractTypesExposingDomainTypes(ProductionAssemblies.Application.GetTypes()).Should().BeEmpty();
    }

    [Fact]
    public void Query_handlers_do_not_depend_on_the_domain_model_they_read_from_the_read_model()
    {
        ApplicationRules.QueryHandlersDependingOnTheDomain(ProductionAssemblies.Application.GetTypes()).Should().BeEmpty();
    }
}
