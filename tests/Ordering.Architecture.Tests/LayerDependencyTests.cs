using NetArchTest.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// The dependency rule: source code dependencies point inwards only.
/// Domain  &lt;-  Application  &lt;-  Infrastructure  &lt;-  Api
/// See docs/02-architecture/clean-architecture-overview.md.
/// </summary>
public class LayerDependencyTests
{
    [Fact]
    public void Domain_does_not_depend_on_Application_Infrastructure_Api_EfCore_AspNet_or_Sqlite()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Domain)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForDomain));

        violations.Should().BeEmpty("the Domain is the innermost layer and may depend on nothing outside itself");
    }

    [Fact]
    public void Domain_assembly_references_only_the_base_class_library()
    {
        var references = ProductionAssemblies.Domain.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name != "netstandard" && name != "mscorlib" && !name.StartsWith("System", StringComparison.Ordinal))
            .ToList();

        references.Should().BeEmpty("Domain has no dependencies at all, not even on other Microsoft.* packages");
    }

    [Fact]
    public void Application_does_not_depend_on_Infrastructure_Api_EfCore_AspNet_or_Sqlite()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Application)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForApplication));

        violations.Should().BeEmpty("Application defines ports; Infrastructure implements them, never the reverse");
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_Api_or_AspNet()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Infrastructure)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForInfrastructure));

        violations.Should().BeEmpty("Infrastructure is hosted by the Api, so it cannot know about it");
    }

    [Fact]
    public void Api_does_not_touch_the_database_directly()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Api)
                .Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForApi));

        violations.Should().BeEmpty("the composition root wires Infrastructure; it does not use EF Core or SQLite itself");
    }
}
