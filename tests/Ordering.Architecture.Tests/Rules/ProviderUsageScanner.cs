using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>
/// Finds code that calls into the SQLite provider assemblies.
/// Why not just NetArchTest namespaces? EF Core's <c>UseSqlite(...)</c> extension is declared in the
/// <c>Microsoft.EntityFrameworkCore</c> namespace, so a namespace rule would never see it.
/// Looking at which ASSEMBLY each called member comes from cannot be fooled that way.
/// </summary>
internal static class ProviderUsageScanner
{
    private static readonly HashSet<string> SqliteAssemblies = new(StringComparer.Ordinal)
    {
        "Microsoft.EntityFrameworkCore.Sqlite",
        "Microsoft.Data.Sqlite",
        "SQLitePCLRaw.core",
        "SQLitePCLRaw.provider.e_sqlite3",
        "SQLitePCLRaw.bundle_e_sqlite3",
    };

    /// <summary>Names of top-level types that use SQLite and do NOT live under <paramref name="allowedNamespace"/>.</summary>
    public static IReadOnlyList<string> TypesUsingSqliteOutside(Assembly assembly, string? allowedNamespace) =>
        ReadUsages(assembly)
            .Where(type => allowedNamespace is null
                || !(type.Namespace + ".").StartsWith(allowedNamespace + ".", StringComparison.Ordinal))
            .Select(type => type.FullName)
            .Distinct()
            .ToList();

    private static List<(string Namespace, string FullName)> ReadUsages(Assembly assembly)
    {
        using var definition = AssemblyDefinition.ReadAssembly(assembly.Location);
        var usages = new List<(string, string)>();

        foreach (var type in definition.MainModule.GetTypes())
        {
            // Lambdas and async state machines compile into nested types: attribute them to the outer type.
            var outer = type;
            while (outer.DeclaringType is not null)
            {
                outer = outer.DeclaringType;
            }

            if (type.Methods.Any(method => method.HasBody && UsesSqlite(method.Body)))
            {
                usages.Add((outer.Namespace, outer.FullName));
            }
        }

        return usages;
    }

    private static bool UsesSqlite(Mono.Cecil.Cil.MethodBody body) =>
        body.Instructions.Any(instruction => instruction.Operand switch
        {
            // TypeReference derives from MemberReference, so it must be matched first.
            TypeReference typeReference => IsSqlite(typeReference.Scope),
            MemberReference member => IsSqlite(member.DeclaringType?.Scope),
            _ => false,
        });

    private static bool IsSqlite(IMetadataScope? scope) =>
        scope is AssemblyNameReference assemblyName && SqliteAssemblies.Contains(assemblyName.Name);
}
