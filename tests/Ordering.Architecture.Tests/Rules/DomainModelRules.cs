using System.Reflection;
using System.Runtime.CompilerServices;
using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>
/// Structural rules NetArchTest cannot express (it matches names, namespaces and dependencies,
/// not property shapes), so they use reflection. NetArchTest still selects WHICH types to inspect.
/// </summary>
internal static class DomainModelRules
{
    /// <summary>Generic collection types whose instances callers can add to or remove from.</summary>
    private static readonly HashSet<Type> MutableCollectionDefinitions =
    [
        typeof(List<>),
        typeof(HashSet<>),
        typeof(SortedSet<>),
        typeof(LinkedList<>),
        typeof(Queue<>),
        typeof(Stack<>),
        typeof(Dictionary<,>),
        typeof(SortedDictionary<,>),
        typeof(System.Collections.ObjectModel.Collection<>),
        typeof(System.Collections.ObjectModel.ObservableCollection<>),
        typeof(ICollection<>),
        typeof(IList<>),
        typeof(ISet<>),
        typeof(IDictionary<,>),
    ];

    /// <summary>True for entities, aggregate roots and value objects: the types that guard invariants.</summary>
    public static bool IsDomainModelType(Type type) =>
        type.IsClass && !type.IsAbstract && (InheritsFromEntity(type) || typeof(ValueObject).IsAssignableFrom(type));

    /// <summary>"Order.Status { get; set; }" is a public setter. So is "init": both let outside code assign state.</summary>
    public static IReadOnlyList<string> PublicSetters(IEnumerable<Type> types) =>
        types
            .Where(IsDomainModelType)
            .SelectMany(type => type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.SetMethod is { IsPublic: true })
                .Select(property => $"{type.FullName}.{property.Name} has a public {(IsInitOnly(property) ? "init" : "set")}ter"))
            .ToList();

    /// <summary>A public field is a setter nobody can intercept.</summary>
    public static IReadOnlyList<string> PublicFields(IEnumerable<Type> types) =>
        types
            .Where(IsDomainModelType)
            .SelectMany(type => type
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Select(field => $"{type.FullName}.{field.Name} is a public field"))
            .ToList();

    /// <summary>
    /// Public members must not hand out List&lt;T&gt;, arrays, IList&lt;T&gt;, ICollection&lt;T&gt;, etc.
    /// Expose IReadOnlyList/IReadOnlyCollection/IEnumerable and add through a method that checks rules.
    /// </summary>
    public static IReadOnlyList<string> MutableCollectionExposure(IEnumerable<Type> types) =>
        types
            .Where(IsDomainModelType)
            .SelectMany(type => ExposedTypes(type)
                .Where(exposed => IsMutableCollection(exposed.Type))
                .Select(exposed => $"{type.FullName}.{exposed.Member} exposes mutable collection {exposed.Type.Name}"))
            .ToList();

    public static bool IsMutableCollection(Type type) =>
        type.IsArray
        || (type.IsGenericType && MutableCollectionDefinitions.Contains(type.GetGenericTypeDefinition()));

    /// <summary>Types that are compiler plumbing, not part of our model (embedded attributes, closures, ...).</summary>
    public static bool IsCompilerNoise(Type type) =>
        type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
        || type.Namespace is null
        || type.Namespace.StartsWith("System.Runtime.CompilerServices", StringComparison.Ordinal)
        || type.Namespace.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal);

    private static IEnumerable<(string Member, Type Type)> ExposedTypes(Type type)
    {
        const BindingFlags publicInstance = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        foreach (var property in type.GetProperties(publicInstance))
        {
            yield return (property.Name, property.PropertyType);
        }

        foreach (var field in type.GetFields(publicInstance))
        {
            yield return (field.Name, field.FieldType);
        }

        foreach (var method in type.GetMethods(publicInstance).Where(method => !method.IsSpecialName))
        {
            yield return ($"{method.Name}() return value", method.ReturnType);
        }
    }

    private static bool InheritsFromEntity(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Entity<>))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInitOnly(PropertyInfo property) =>
        property.SetMethod!.ReturnParameter
            .GetRequiredCustomModifiers()
            .Contains(typeof(IsExternalInit));
}
