using System.Reflection;
using NetArchTest.Rules;

namespace Ordering.Architecture.Tests.Rules;

internal static class NamespaceRules
{
    /// <summary>
    /// Types of <paramref name="assembly"/> that do not live under <paramref name="expectedPrefix"/>,
    /// ignoring compiler plumbing (closures, embedded attributes).
    /// </summary>
    public static IReadOnlyList<string> TypesOutside(Assembly assembly, string expectedPrefix) =>
        Types.InAssembly(assembly)
            .That().DoNotResideInNamespaceStartingWith(expectedPrefix)
            .GetTypes()
            .Where(type => !DomainModelRules.IsCompilerNoise(type))
            .Select(type => type.FullName ?? type.Name)
            .ToList();
}
