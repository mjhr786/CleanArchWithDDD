using NetArchTest.Rules;
using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// Tactical-design rules: an entity or value object must not let outside code put it in an invalid state.
/// See docs/02-architecture/architecture-tests.md.
/// </summary>
public class DomainModelRulesTests
{
    private static IEnumerable<Type> DomainTypes() =>
        Types.InAssembly(ProductionAssemblies.Domain)
            .That().ResideInNamespaceStartingWith(ProductionAssemblies.DomainNamespace)
            .GetTypes();

    [Fact]
    public void Domain_assembly_is_actually_being_inspected()
    {
        // Guards against a rule that passes only because it looked at nothing.
        DomainTypes().Should().NotBeEmpty();
    }

    [Fact]
    public void Entities_and_value_objects_have_no_public_setters_or_init_accessors()
    {
        DomainModelRules.PublicSetters(DomainTypes())
            .Should().BeEmpty("state changes only through methods that protect invariants");
    }

    [Fact]
    public void Entities_and_value_objects_have_no_public_fields()
    {
        DomainModelRules.PublicFields(DomainTypes())
            .Should().BeEmpty("a public field is a setter nobody can intercept");
    }

    [Fact]
    public void Aggregates_do_not_expose_mutable_collections()
    {
        DomainModelRules.MutableCollectionExposure(DomainTypes())
            .Should().BeEmpty("expose IReadOnlyCollection/IReadOnlyList and add through a method that checks the rules");
    }

    [Fact]
    public void Domain_events_live_in_an_Events_namespace()
    {
        var violations = Violations.Of(
            Types.InAssembly(ProductionAssemblies.Domain)
                .That().ImplementInterface(typeof(Ordering.Domain.Abstractions.IDomainEvent)).And().AreClasses()
                .Should().ResideInNamespaceContaining(".Events"));

        violations.Should().BeEmpty("events sit next to the aggregate that raises them, in an .Events namespace");
    }
}
