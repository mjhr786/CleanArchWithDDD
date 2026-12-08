using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Shared.Messaging;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;

namespace Ordering.Api.Composition;

/// <summary>
/// Wires the Application layer into the container. This is COMPOSITION, so it lives in the Api: Application itself has no
/// reference to a DI container. It shows what "magic" registration is: find every class that implements a handler interface
/// and register it under that interface. Nothing here decides business behaviour.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers dispatchers, handlers, validators and event handlers. The PORTS they depend on (repositories, unit of work,
    /// catalog, publisher, ...) are registered by Infrastructure; <c>IApplicationLogger</c> is adapted here.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var applicationAssembly = typeof(ICommandHandler<,>).Assembly;

        RegisterImplementationsOf(services, applicationAssembly, typeof(ICommandHandler<,>));
        RegisterImplementationsOf(services, applicationAssembly, typeof(IQueryHandler<,>));
        RegisterImplementationsOf(services, applicationAssembly, typeof(IValidator<>));
        RegisterImplementationsOf(services, applicationAssembly, typeof(IDomainEventHandler<>));
        RegisterImplementationsOf(services, applicationAssembly, typeof(IIntegrationEventHandler<>));

        // The saga's process manager: a plain class, scoped so it shares the request's unit of work with the order it changes.
        services.AddScoped<OrderFulfillmentProcess>();

        services.AddSingleton<IApplicationLogger>(provider =>
            new MicrosoftApplicationLogger(provider.GetRequiredService<ILoggerFactory>().CreateLogger("Ordering.Application")));

        // Scoped = one per HTTP request. The pipeline holds the request's unit of work, so it must not outlive the request.
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<ICommandDispatcher>(provider => new CommandDispatcher(provider, Pipelines.ForCommands(provider)));
        services.AddScoped<IQueryDispatcher>(provider => new QueryDispatcher(provider, Pipelines.ForQueries(provider)));

        return services;
    }

    internal static void RegisterImplementationsOf(IServiceCollection services, System.Reflection.Assembly assembly, Type openGenericInterface)
    {
        // Open generic classes are skipped on purpose: they are the DECORATORS (LoggingCommandDecorator<,> ...). They also
        // implement ICommandHandler<,>, but they are never looked up by the container; the dispatcher wraps them around a handler.
        foreach (var implementation in assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            foreach (var closedInterface in implementation.GetInterfaces()
                         .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == openGenericInterface))
            {
                services.AddScoped(closedInterface, implementation);
            }
        }
    }
}
