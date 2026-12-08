using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>
/// Rules that keep two bounded contexts in one deployable honest (docs/07-integration/bounded-context-integration.md).
/// Each rule takes its input as a parameter so a self-test can feed it a deliberately wrong sample.
/// </summary>
internal static class ModularMonolithRules
{
    /// <summary>Project references of a .csproj whose name starts with one of the forbidden prefixes (for example "Inventory.").</summary>
    public static IReadOnlyList<string> ProjectReferencesWithPrefix(XDocument project, params string[] forbiddenPrefixes) =>
        project.Descendants("ProjectReference")
            .Select(element => Path.GetFileNameWithoutExtension((string)element.Attribute("Include")!))
            .Where(name => forbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .Order()
            .ToList();

    /// <summary>Referenced assemblies (compiled references, not just source "using"s) starting with one of the prefixes.</summary>
    public static IReadOnlyList<string> ReferencedAssembliesWithPrefix(Assembly assembly, params string[] forbiddenPrefixes) =>
        assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => forbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .Order()
            .ToList();

    /// <summary>Referenced assemblies that are not part of the base class library (the Contracts project may have none).</summary>
    public static IReadOnlyList<string> NonBaseClassLibraryReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name != "netstandard" && name != "mscorlib" && !name.StartsWith("System", StringComparison.Ordinal))
            .ToList();

    /// <summary>
    /// A contracts project is a published language: only <c>record</c>s and <c>enum</c>s (data, no behaviour to share,
    /// no base classes that would couple the contexts). A record is recognised by the compiler-generated <c>&lt;Clone&gt;$</c> method.
    /// </summary>
    public static IReadOnlyList<string> TypesThatAreNeitherRecordsNorEnums(IEnumerable<Type> types) =>
        types
            .Where(type => !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Where(type => !type.IsEnum && !IsRecord(type))
            .Select(type => $"{type.FullName} is neither a record nor an enum")
            .ToList();

    public static bool IsRecord(Type type) =>
        type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null;
}
