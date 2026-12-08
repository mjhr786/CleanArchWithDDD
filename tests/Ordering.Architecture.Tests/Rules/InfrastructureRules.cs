using System.Reflection;
using System.Text.RegularExpressions;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>Rules for the Infrastructure layer (docs/05-infrastructure/).</summary>
internal static partial class InfrastructureRules
{
    public const string ProviderMarker = "// PROVIDER-SPECIFIC (SQLite)";

    /// <summary>
    /// A repository or read adapter hands out RESULTS (aggregates, DTOs), never a query the caller can keep composing.
    /// An <c>IQueryable</c> leaving the repository lets every caller write its own SQL-shaped LINQ, so the repository stops being
    /// the one place that knows how data is fetched (docs/05-infrastructure/repository-and-unit-of-work.md).
    /// Looks at public methods and properties, including <c>Task&lt;IQueryable&lt;T&gt;&gt;</c>.
    /// </summary>
    public static IReadOnlyList<string> PublicMembersExposingQueryable(IEnumerable<Type> types) =>
        types
            .Where(type => type.IsPublic || type.IsNestedPublic)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Select(method => (Member: $"{type.FullName}.{method.Name}", Type: method.ReturnType))
                .Concat(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                    .Select(property => (Member: $"{type.FullName}.{property.Name}", Type: property.PropertyType))))
            .Where(member => ContainsQueryable(member.Type))
            .Select(member => $"{member.Member} exposes IQueryable")
            .Distinct()
            .ToList();

    /// <summary>
    /// Every top-level type in a provider-specific file must be announced with the marker comment, so a reader (and a grep)
    /// can tell at a glance that the class exists only because of SQLite. Input is (path, content) pairs so the rule can be
    /// proven against a deliberately unmarked sample.
    /// </summary>
    public static IReadOnlyList<string> ProviderSpecificFilesWithoutMarker(IEnumerable<(string Path, string Content)> files) =>
        files
            .Select(file => (file.Path, Types: TopLevelTypeDeclaration().Count(file.Content), Markers: CountOccurrences(file.Content, ProviderMarker)))
            .Where(file => file.Types > 0 && file.Markers < file.Types)
            .Select(file => $"{file.Path} declares {file.Types} type(s) but has {file.Markers} '{ProviderMarker}' marker(s)")
            .ToList();

    private static bool ContainsQueryable(Type type)
    {
        if (type.IsGenericType && type.GetGenericArguments().Any(ContainsQueryable))
        {
            return true;
        }

        return type == typeof(IQueryable)
            || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IQueryable<>));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    [GeneratedRegex(@"^(?:public|internal)\s+(?:(?:sealed|static|abstract|partial|readonly)\s+)*(?:class|record|struct|interface|enum)\s", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TopLevelTypeDeclaration();
}
