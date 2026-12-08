using System.Xml.Linq;
using NetArchTest.Rules;
using Ordering.Architecture.Tests.Fixtures.Modular;
using Ordering.Architecture.Tests.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests;

/// <summary>
/// Two bounded contexts, one deployable. Ordering and Inventory may talk ONLY through Shared.Contracts (messages) and
/// Shared.Messaging (the bus). The Api is the composition root and the single place allowed to know both.
/// See docs/07-integration/bounded-context-integration.md.
/// </summary>
public class ModularMonolithTests
{
    private static readonly System.Reflection.Assembly TestAssembly = typeof(BadContractClass).Assembly;

    private static readonly string[] OrderingProjects = ["Ordering.Domain", "Ordering.Application", "Ordering.Infrastructure"];
    private static readonly string[] InventoryProjects = ["Inventory.Domain", "Inventory.Application", "Inventory.Infrastructure"];

    public static TheoryData<string> OrderingProjectNames => new(OrderingProjects);

    public static TheoryData<string> InventoryProjectNames => new(InventoryProjects);

    // ---- no references between the contexts ---------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(OrderingProjectNames))]
    public void Ordering_projects_do_not_reference_Inventory_projects(string project) =>
        ModularMonolithRules.ProjectReferencesWithPrefix(XDocument.Load(RepositoryLayout.ProjectFile(project)), "Inventory.")
            .Should().BeEmpty();

    [Theory]
    [MemberData(nameof(InventoryProjectNames))]
    public void Inventory_projects_do_not_reference_Ordering_projects(string project) =>
        ModularMonolithRules.ProjectReferencesWithPrefix(XDocument.Load(RepositoryLayout.ProjectFile(project)), "Ordering.")
            .Should().BeEmpty();

    [Theory]
    [InlineData("Shared.Contracts")]
    [InlineData("Shared.Messaging")]
    public void Shared_projects_reference_neither_context(string project) =>
        ModularMonolithRules.ProjectReferencesWithPrefix(XDocument.Load(RepositoryLayout.ProjectFile(project)), "Ordering.", "Inventory.")
            .Should().BeEmpty();

    [Fact]
    public void Compiled_Ordering_assemblies_do_not_reference_Inventory_and_the_other_way_round()
    {
        foreach (var assembly in new[] { ProductionAssemblies.Domain, ProductionAssemblies.Application, ProductionAssemblies.Infrastructure })
        {
            ModularMonolithRules.ReferencedAssembliesWithPrefix(assembly, "Inventory.").Should().BeEmpty(assembly.GetName().Name);
        }

        foreach (var assembly in new[] { ProductionAssemblies.InventoryDomain, ProductionAssemblies.InventoryApplication, ProductionAssemblies.InventoryInfrastructure })
        {
            ModularMonolithRules.ReferencedAssembliesWithPrefix(assembly, "Ordering.").Should().BeEmpty(assembly.GetName().Name);
        }
    }

    [Fact]
    public void No_Ordering_type_depends_on_an_Inventory_namespace_and_the_other_way_round()
    {
        Violations.Of(Types.InAssemblies([ProductionAssemblies.Domain, ProductionAssemblies.Application, ProductionAssemblies.Infrastructure])
                .Should().NotHaveDependencyOnAny("Inventory"))
            .Should().BeEmpty();

        Violations.Of(Types.InAssemblies([ProductionAssemblies.InventoryDomain, ProductionAssemblies.InventoryApplication, ProductionAssemblies.InventoryInfrastructure])
                .Should().NotHaveDependencyOnAny("Ordering"))
            .Should().BeEmpty();
    }

    [Fact]
    public void Only_the_composition_root_references_both_contexts()
    {
        var api = XDocument.Load(RepositoryLayout.ProjectFile("Ordering.Api"));
        ModularMonolithRules.ProjectReferencesWithPrefix(api, "Inventory.").Should().NotBeEmpty("the Api hosts Inventory");

        var sourceRoot = Path.Combine(RepositoryLayout.Root, "src");
        var bothContexts = Directory.GetFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories)
            .Where(path => ModularMonolithRules.ProjectReferencesWithPrefix(XDocument.Load(path), "Ordering.").Count > 0
                           && ModularMonolithRules.ProjectReferencesWithPrefix(XDocument.Load(path), "Inventory.").Count > 0)
            .Select(Path.GetFileNameWithoutExtension);

        bothContexts.Should().Equal("Ordering.Api");
    }

    // ---- the contracts project ----------------------------------------------------------------------------------------

    [Fact]
    public void Contracts_reference_no_project_and_no_package()
    {
        XDocument.Load(RepositoryLayout.ProjectFile("Shared.Contracts")).Descendants("ProjectReference").Should().BeEmpty();
        XDocument.Load(RepositoryLayout.ProjectFile("Shared.Contracts")).Descendants("PackageReference").Should().BeEmpty();
        ModularMonolithRules.NonBaseClassLibraryReferences(ProductionAssemblies.Contracts).Should().BeEmpty();
    }

    [Fact]
    public void Contracts_contain_only_records_and_enums()
    {
        ModularMonolithRules.TypesThatAreNeitherRecordsNorEnums(ProductionAssemblies.Contracts.GetTypes()).Should().BeEmpty();
    }

    [Fact]
    public void Messaging_references_only_the_contracts()
    {
        ModularMonolithRules.ReferencedAssembliesWithPrefix(ProductionAssemblies.Messaging, "Ordering.", "Inventory.").Should().BeEmpty();
    }

    // ---- integration events live at the edges -------------------------------------------------------------------------

    [Fact]
    public void Domain_layers_never_use_integration_events_or_the_bus()
    {
        string[] forbidden = ["Shared.Contracts", "Shared.Messaging"];

        Violations.Of(Types.InAssemblies([ProductionAssemblies.Domain, ProductionAssemblies.InventoryDomain])
                .Should().NotHaveDependencyOnAny(forbidden))
            .Should().BeEmpty("domain events are the domain's language; integration events are a published contract for OTHER contexts");

        foreach (var assembly in new[] { ProductionAssemblies.Domain, ProductionAssemblies.InventoryDomain })
        {
            ModularMonolithRules.ReferencedAssembliesWithPrefix(assembly, forbidden).Should().BeEmpty(assembly.GetName().Name);
        }
    }

    // ---- Inventory keeps the same layering and provider isolation as Ordering -----------------------------------------

    [Fact]
    public void Inventory_Domain_depends_on_nothing_outside_itself()
    {
        Violations.Of(Types.InAssembly(ProductionAssemblies.InventoryDomain).Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForInventoryDomain))
            .Should().BeEmpty();
        ModularMonolithRules.NonBaseClassLibraryReferences(ProductionAssemblies.InventoryDomain).Should().BeEmpty();
    }

    [Fact]
    public void Inventory_Application_depends_on_neither_Infrastructure_EfCore_AspNet_nor_Sqlite()
    {
        Violations.Of(Types.InAssembly(ProductionAssemblies.InventoryApplication).Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForInventoryApplication))
            .Should().BeEmpty();
    }

    [Fact]
    public void Inventory_Infrastructure_does_not_depend_on_the_Api_or_AspNet()
    {
        Violations.Of(Types.InAssembly(ProductionAssemblies.InventoryInfrastructure).Should().NotHaveDependencyOnAny(ForbiddenDependencies.ForInventoryInfrastructure))
            .Should().BeEmpty();
    }

    [Fact]
    public void Inventory_uses_the_sqlite_provider_only_inside_its_SqliteSpecific_namespace()
    {
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.InventoryDomain, allowedNamespace: null).Should().BeEmpty();
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.InventoryApplication, allowedNamespace: null).Should().BeEmpty();
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.InventoryInfrastructure, ProductionAssemblies.InventorySqliteSpecificNamespace).Should().BeEmpty();
        ProviderUsageScanner.TypesUsingSqliteOutside(ProductionAssemblies.InventoryInfrastructure, allowedNamespace: null)
            .Should().Contain(name => name.StartsWith(ProductionAssemblies.InventorySqliteSpecificNamespace, StringComparison.Ordinal), "guards against a scanner that finds nothing");
    }

    [Fact]
    public void Every_type_in_Inventorys_SqliteSpecific_carries_the_PROVIDER_SPECIFIC_marker_comment()
    {
        var folder = Path.Combine(RepositoryLayout.Root, "src", "Inventory.Infrastructure", "Persistence", "SqliteSpecific");
        var files = Directory.GetFiles(folder, "*.cs").Select(path => (path, File.ReadAllText(path))).ToList();

        files.Should().NotBeEmpty();
        InfrastructureRules.ProviderSpecificFilesWithoutMarker(files).Should().BeEmpty();
    }

    [Fact]
    public void Inventory_repositories_and_read_adapters_never_expose_IQueryable()
    {
        var types = new[] { ProductionAssemblies.InventoryDomain, ProductionAssemblies.InventoryApplication, ProductionAssemblies.InventoryInfrastructure }
            .SelectMany(assembly => assembly.GetTypes());

        InfrastructureRules.PublicMembersExposingQueryable(types).Should().BeEmpty();
    }

    // ---- self-tests: every rule above must be able to fail ------------------------------------------------------------

    [Fact]
    public void Self_test_project_reference_rule_flags_a_cross_context_reference_in_a_csproj()
    {
        var bad = XDocument.Parse("""
            <Project><ItemGroup>
              <ProjectReference Include="..\Inventory.Domain\Inventory.Domain.csproj" />
              <ProjectReference Include="..\Shared.Contracts\Shared.Contracts.csproj" />
            </ItemGroup></Project>
            """);

        ModularMonolithRules.ProjectReferencesWithPrefix(bad, "Inventory.").Should().Equal("Inventory.Domain");
        ModularMonolithRules.ProjectReferencesWithPrefix(bad, "Ordering.").Should().BeEmpty();
    }

    [Fact]
    public void Self_test_assembly_reference_rule_sees_references_the_test_project_really_has()
    {
        ModularMonolithRules.ReferencedAssembliesWithPrefix(TestAssembly, "Inventory.", "Shared.").Should().NotBeEmpty();
    }

    [Fact]
    public void Self_test_contract_shape_rule_flags_a_class_and_accepts_records_and_enums()
    {
        ModularMonolithRules.TypesThatAreNeitherRecordsNorEnums([typeof(BadContractClass), typeof(GoodContractRecord), typeof(GoodContractEnum)])
            .Should().ContainSingle().Which.Should().Contain(nameof(BadContractClass));
    }

    [Fact]
    public void Self_test_contracts_assembly_really_contains_several_records_so_the_rule_is_not_vacuous()
    {
        ProductionAssemblies.Contracts.GetTypes().Count(ModularMonolithRules.IsRecord).Should().BeGreaterThanOrEqualTo(6);
    }

    [Fact]
    public void Self_test_non_BCL_reference_rule_flags_an_assembly_with_other_references()
    {
        ModularMonolithRules.NonBaseClassLibraryReferences(TestAssembly).Should().NotBeEmpty();
    }

    [Fact]
    public void Self_test_domain_rule_flags_a_domain_type_that_uses_an_integration_event()
    {
        var violations = Violations.Of(
            Types.InAssembly(TestAssembly)
                .That().ResideInNamespace(typeof(BadContractClass).Namespace!)
                .Should().NotHaveDependencyOnAny("Shared.Contracts", "Shared.Messaging"));

        violations.Should().Contain(typeof(DomainTypeUsingAnIntegrationEvent).FullName!);
        violations.Should().NotContain(typeof(DomainTypeWithoutContracts).FullName!);
    }

    [Fact]
    public void Self_test_cross_context_dependency_rule_flags_a_type_that_uses_the_other_context()
    {
        Violations.Of(Types.InAssembly(TestAssembly).That().HaveName(nameof(CrossContextUser)).Should().NotHaveDependencyOnAny("Inventory"))
            .Should().Contain(typeof(CrossContextUser).FullName!);
    }
}

/// <summary>DELIBERATELY WRONG: an Ordering-side type reaching into the Inventory domain.</summary>
public sealed class CrossContextUser
{
    public Inventory.Domain.Stock.Sku? Sku { get; init; }
}
