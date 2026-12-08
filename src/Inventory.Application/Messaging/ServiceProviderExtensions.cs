namespace Inventory.Application.Messaging;

/// <summary>
/// System.IServiceProvider is part of the base class library, so Application can ask "give me a handler for this"
/// without referencing any DI container package. The Api's container is what actually answers.
/// </summary>
internal static class ServiceProviderExtensions
{
    public static T GetRequired<T>(this IServiceProvider services)
        where T : notnull =>
        (T?)services.GetService(typeof(T))
        ?? throw new InvalidOperationException($"No service of type {typeof(T).Name} is registered. Register it in the composition root (Ordering.Api hosts both contexts).");

    public static IReadOnlyList<T> GetAll<T>(this IServiceProvider services) =>
        ((IEnumerable<T>?)services.GetService(typeof(IEnumerable<T>)))?.ToList() ?? [];
}
