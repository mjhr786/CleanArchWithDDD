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
}
