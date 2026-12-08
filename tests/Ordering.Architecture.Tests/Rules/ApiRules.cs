using System.Reflection;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>Rules for the presentation layer (docs/06-presentation/thin-endpoints-fat-domain.md).</summary>
internal static class ApiRules
{
    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>
    /// An endpoint (and a contract) talks in HTTP-shaped types and Application commands/queries. A Domain type in a parameter,
    /// return type, field or property means the Domain model has leaked into the public surface: a refactoring of the Domain
    /// would then change the HTTP contract. Looks at every declared member, public or not, including generic arguments
    /// (<c>Task&lt;Order&gt;</c>), and skips compiler-generated members (lambdas, state machines).
    /// <paramref name="allowedNamespaces"/> are Domain namespaces that may appear (the endpoint's helpers legitimately use none).
    /// </summary>
    public static IReadOnlyList<string> MembersUsingDomainTypes(IEnumerable<Type> types, params string[] allowedNamespaces) =>
        types
            .Where(type => !IsCompilerGenerated(type))
            .SelectMany(type => MemberTypes(type).Select(member => (Type: type, member.Member, member.Used)))
            .Where(entry => IsDomainType(entry.Used, allowedNamespaces))
            .Select(entry => $"{entry.Type.FullName}.{entry.Member} uses the Domain type {entry.Used.FullName}")
            .Distinct()
            .ToList();

    private static IEnumerable<(string Member, Type Used)> MemberTypes(Type type)
    {
        foreach (var method in type.GetMethods(AllDeclared).Where(method => !IsCompilerGenerated(method)))
        {
            foreach (var used in Flatten(method.ReturnType))
            {
                yield return (method.Name, used);
            }

            foreach (var used in method.GetParameters().SelectMany(parameter => Flatten(parameter.ParameterType)))
            {
                yield return (method.Name, used);
            }
        }

        foreach (var field in type.GetFields(AllDeclared).Where(field => !IsCompilerGenerated(field)))
        {
            foreach (var used in Flatten(field.FieldType))
            {
                yield return (field.Name, used);
            }
        }

        foreach (var property in type.GetProperties(AllDeclared))
        {
            foreach (var used in Flatten(property.PropertyType))
            {
                yield return (property.Name, used);
            }
        }
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type.HasElementType)
        {
            foreach (var inner in Flatten(type.GetElementType()!))
            {
                yield return inner;
            }

            yield break;
        }

        yield return type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments().SelectMany(Flatten))
            {
                yield return argument;
            }
        }
    }

    private static bool IsDomainType(Type type, string[] allowedNamespaces) =>
        type.Namespace is { } ns
        && ns.StartsWith("Ordering.Domain", StringComparison.Ordinal)
        && !allowedNamespaces.Any(allowed => ns.StartsWith(allowed, StringComparison.Ordinal));

    private static bool IsCompilerGenerated(MemberInfo member) =>
        member.Name.Contains('<', StringComparison.Ordinal)
        || member.GetCustomAttributes(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false).Length > 0;
}
