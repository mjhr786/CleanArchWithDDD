using System.Reflection;
using System.Text.RegularExpressions;

namespace Docs.Tests;

/// <summary>
/// Rule (b): a type named in the docs must exist in the compiled assemblies. Two conventions (docs/12-keeping-docs-honest.md):
/// <list type="number">
/// <item><c>[[Namespace.Type]]</c>: an explicit claim. It must resolve to a TYPE. Use it where a sentence depends on the type existing.</item>
/// <item>A back-ticked fully-qualified name rooted in one of our namespaces (<c>`Ordering.Domain.Orders.Order`</c>). It must resolve to a
/// type, a member of a type, a namespace or a project/assembly name.</item>
/// </list>
/// </summary>
public partial class TypeReferenceTests
{
    private static readonly Assembly[] ProductionAssemblies =
    [
        typeof(Ordering.Domain.Abstractions.IDomainEvent).Assembly,
        typeof(Ordering.Application.Messaging.ICommandDispatcher).Assembly,
        typeof(Ordering.Infrastructure.PersistenceOptions).Assembly,
        typeof(Program).Assembly,
        typeof(Inventory.Domain.Stock.StockItem).Assembly,
        typeof(Inventory.Application.Messaging.CommandDispatcher).Assembly,
        typeof(Inventory.Infrastructure.InventoryPersistenceOptions).Assembly,
        typeof(Shared.Contracts.IntegrationEvent).Assembly,
        typeof(Shared.Messaging.IIntegrationEventBus).Assembly,
    ];

    private static readonly Lazy<Catalog> Known = new(() => new Catalog(ProductionAssemblies));

    [Fact]
    public void Every_double_bracket_type_reference_names_an_existing_type()
    {
        var missing = new List<string>();

        foreach (var file in MarkdownCorpus.Files())
        {
            var text = MarkdownCorpus.WithoutCodeFences(File.ReadAllText(file));
            foreach (Match match in ExplicitReference().Matches(text))
            {
                if (!Known.Value.IsType(match.Groups["name"].Value))
                {
                    missing.Add($"{MarkdownCorpus.Relative(file)}:{MarkdownCorpus.LineOf(text, match.Index)} -> [[{match.Groups["name"].Value}]]");
                }
            }
        }

        missing.Should().BeEmpty("a [[Type]] reference is a claim that the type exists:\n" + string.Join('\n', missing));
    }

    [Fact]
    public void Every_backticked_fully_qualified_name_resolves_to_something_real()
    {
        var missing = new List<string>();

        foreach (var file in MarkdownCorpus.Files())
        {
            var text = MarkdownCorpus.WithoutCodeFences(File.ReadAllText(file));
            foreach (Match match in BacktickedName().Matches(text))
            {
                var name = match.Groups["name"].Value.TrimEnd('.');
                if (!LooksLikeFileOrConfig(name) && !Known.Value.Resolves(name))
                {
                    missing.Add($"{MarkdownCorpus.Relative(file)}:{MarkdownCorpus.LineOf(text, match.Index)} -> `{name}`");
                }
            }
        }

        missing.Should().BeEmpty("fix the doc, or the code, so they agree:\n" + string.Join('\n', missing.Distinct()));
    }

    [Fact]
    public void The_catalog_knows_real_types_namespaces_members_and_rejects_invented_ones()
    {
        Known.Value.IsType("Ordering.Domain.Orders.Order").Should().BeTrue();
        Known.Value.IsType("Ordering.Domain.Orders.OrderStatusTypo").Should().BeFalse();
        Known.Value.Resolves("Ordering.Domain.Orders.Order.AddLine").Should().BeTrue("a member of a real type");
        Known.Value.Resolves("Ordering.Domain.Orders.Order.NoSuchMember").Should().BeFalse();
        Known.Value.Resolves("Ordering.Infrastructure.Persistence.SqliteSpecific").Should().BeTrue("a namespace");
        Known.Value.Resolves("Inventory.Domain").Should().BeTrue("a project / assembly");
        Known.Value.Resolves("Ordering.Nonexistent.Thing").Should().BeFalse();
    }

    [Fact]
    public void Reference_extraction_understands_both_conventions_and_skips_code_fences()
    {
        var text = MarkdownCorpus.WithoutCodeFences("A [[Ordering.Domain.Orders.Order]] and `Shared.Contracts.IntegrationEvent`.\n```\n[[Ghost.Type]]\n```\n");

        ExplicitReference().Matches(text).Select(match => match.Groups["name"].Value).Should().Equal("Ordering.Domain.Orders.Order");
        BacktickedName().Matches(text).Select(match => match.Groups["name"].Value).Should().Equal("Shared.Contracts.IntegrationEvent");
    }

    private static bool LooksLikeFileOrConfig(string name) =>
        new[] { ".cs", ".csproj", ".json", ".md", ".http", ".db", ".sln", ".props", ".config" }.Any(ext => name.EndsWith(ext, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\[\[(?<name>[A-Za-z_][A-Za-z0-9_.]*)\]\]", RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitReference();

    [GeneratedRegex(@"`(?<name>(?:Ordering|Inventory|Shared)\.[A-Za-z_][A-Za-z0-9_.]*)`", RegexOptions.CultureInvariant)]
    private static partial Regex BacktickedName();

    /// <summary>Every type, namespace, project name and member name of the production assemblies.</summary>
    private sealed class Catalog
    {
        private readonly HashSet<string> _types = new(StringComparer.Ordinal);
        private readonly HashSet<string> _namespaces = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> _members = new(StringComparer.Ordinal);

        public Catalog(IEnumerable<Assembly> assemblies)
        {
            // Test projects are real projects the docs may name; they are not production assemblies, so list them from the folder names.
            foreach (var directory in Directory.GetDirectories(Path.Combine(MarkdownCorpus.Root, "tests")))
            {
                _namespaces.Add(Path.GetFileName(directory));
            }

            foreach (var assembly in assemblies)
            {
                _namespaces.Add(assembly.GetName().Name!);
                foreach (var type in assembly.GetTypes())
                {
                    var full = (type.FullName ?? type.Name).Replace('+', '.');
                    var generic = full.IndexOf('`', StringComparison.Ordinal);
                    full = generic >= 0 ? full[..generic] : full;
                    _types.Add(full);

                    var members = _members.TryGetValue(full, out var existing) ? existing : _members[full] = [];
                    foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    {
                        members.Add(member.Name);
                    }

                    for (var ns = type.Namespace; !string.IsNullOrEmpty(ns); ns = ns.Contains('.', StringComparison.Ordinal) ? ns[..ns.LastIndexOf('.')] : null)
                    {
                        _namespaces.Add(ns);
                    }
                }
            }
        }

        public bool IsType(string name) => _types.Contains(name);

        public bool Resolves(string name)
        {
            if (_types.Contains(name) || _namespaces.Contains(name))
            {
                return true;
            }

            var lastDot = name.LastIndexOf('.');
            return lastDot > 0
                && _members.TryGetValue(name[..lastDot], out var members)
                && members.Contains(name[(lastDot + 1)..]);
        }
    }
}
