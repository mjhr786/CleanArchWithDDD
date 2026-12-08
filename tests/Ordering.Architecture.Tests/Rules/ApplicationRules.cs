using System.Reflection;
using Ordering.Application.IntegrationEvents;
using Ordering.Application.Messaging;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests.Rules;

/// <summary>
/// Rules for the Application layer that NetArchTest cannot express (they inspect the SHAPE of public types), so they use reflection.
/// </summary>
internal static class ApplicationRules
{
    /// <summary>
    /// The public CONTRACT of the Application layer (commands, queries, DTOs, integration events) must be made of primitives
    /// and other contract types. A property of type <c>Money</c> or <c>OrderId</c> would hand the Api (and every client
    /// serializer) a domain type, tying the HTTP contract to the domain model.
    /// </summary>
    public static IReadOnlyList<string> ContractTypesExposingDomainTypes(IEnumerable<Type> types) =>
        types
            .Where(type => type.IsPublic && !DomainModelRules.IsCompilerNoise(type) && IsContractType(type))
            .SelectMany(type => ExposedTypes(type)
                .Where(IsDomainType)
                .Select(exposed => $"{type.FullName} exposes domain type {exposed.FullName}"))
            .Distinct()
            .ToList();

    /// <summary>
    /// A query handler reads from the read model only. If it depends on ANY domain type (an aggregate, a repository, an id)
    /// it has started loading aggregates to answer a question, which defeats the read/write split.
    /// </summary>
    public static IReadOnlyList<string> QueryHandlersDependingOnTheDomain(IEnumerable<Type> types) =>
        types
            .Where(type => type.IsClass && !type.IsAbstract && ImplementsOpenGeneric(type, typeof(IQueryHandler<,>)))
            .SelectMany(type => DependencyTypes(type)
                .Where(IsDomainType)
                .Select(dependency => $"{type.FullName} depends on domain type {dependency.FullName}"))
            .Distinct()
            .ToList();

    public static bool IsContractType(Type type) =>
        ImplementsOpenGeneric(type, typeof(ICommand<>))
        || ImplementsOpenGeneric(type, typeof(IQuery<>))
        || typeof(IIntegrationEvent).IsAssignableFrom(type)
        || type.Name.EndsWith("Dto", StringComparison.Ordinal)
        || (type.Namespace?.EndsWith(".Dtos", StringComparison.Ordinal) ?? false);

    private static bool IsDomainType(Type type) =>
        type.Namespace is { } ns
        && (ns == ProductionAssemblies.DomainNamespace || ns.StartsWith(ProductionAssemblies.DomainNamespace + ".", StringComparison.Ordinal));

    private static bool ImplementsOpenGeneric(Type type, Type openGeneric) =>
        type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == openGeneric);

    /// <summary>Types a contract exposes: public properties, public fields, constructor parameters, and their generic arguments.</summary>
    private static IEnumerable<Type> ExposedTypes(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.PropertyType)
            .Concat(type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => f.FieldType))
            .Concat(type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType))
            .SelectMany(Flatten);

    /// <summary>What a class is built from: constructor parameters and ALL fields (private ones too).</summary>
    private static IEnumerable<Type> DependencyTypes(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .Concat(type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Select(f => f.FieldType))
            .SelectMany(Flatten);

    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            foreach (var inner in Flatten(element))
            {
                yield return inner;
            }
        }

        if (type.IsGenericType)
        {
            foreach (var inner in type.GetGenericArguments().SelectMany(Flatten))
            {
                yield return inner;
            }
        }
    }
}
