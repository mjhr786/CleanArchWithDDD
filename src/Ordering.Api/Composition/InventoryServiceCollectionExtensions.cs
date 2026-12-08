using Inventory.Application.Abstractions;
using Inventory.Application.Messaging;
using Inventory.Application.Messaging.Decorators;
using Inventory.Application.Validation;
using Shared.Messaging;

namespace Ordering.Api.Composition;

/// <summary>
/// Wires the Inventory bounded context into the container. This host (Ordering.Api) is the ONE place that knows both contexts
/// (docs/07-integration/modular-monolith-vs-microservices.md): Inventory is registered here exactly as it would be in a host of its
/// own, so extracting it later means moving THIS file's calls into another Program.cs.
/// </summary>
public static class InventoryServiceCollectionExtensions
{
    /// <summary>Dispatchers, handlers, validators and event handlers of Inventory.Application (the same job as Ordering's AddApplication).</summary>
    public static IServiceCollection AddInventoryApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var applicationAssembly = typeof(Inventory.Application.Messaging.ICommandHandler<,>).Assembly;

        ApplicationServiceCollectionExtensions.RegisterImplementationsOf(services, applicationAssembly, typeof(Inventory.Application.Messaging.ICommandHandler<,>));
        ApplicationServiceCollectionExtensions.RegisterImplementationsOf(services, applicationAssembly, typeof(Inventory.Application.Messaging.IQueryHandler<,>));
        ApplicationServiceCollectionExtensions.RegisterImplementationsOf(services, applicationAssembly, typeof(IValidator<>));
        ApplicationServiceCollectionExtensions.RegisterImplementationsOf(services, applicationAssembly, typeof(Inventory.Application.Messaging.IDomainEventHandler<>));
        ApplicationServiceCollectionExtensions.RegisterImplementationsOf(services, applicationAssembly, typeof(IIntegrationEventHandler<>));

        services.AddSingleton<IApplicationLogger>(provider =>
            new InventoryApplicationLogger(provider.GetRequiredService<ILoggerFactory>().CreateLogger("Inventory.Application")));
        services.AddSingleton(new ConcurrencyRetryOptions
        {
            MaxAttempts = configuration.GetValue("Inventory:ConcurrencyRetry:MaxAttempts", 3),
        });

        services.AddScoped<MessageContext>();
        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<ICommandDispatcher>(provider => new CommandDispatcher(provider, Pipelines.ForCommands(provider)));
        services.AddScoped<IQueryDispatcher>(provider => new QueryDispatcher(provider, Pipelines.ForQueries(provider)));
        return services;
    }

    /// <summary>
    /// The in-memory bus both contexts share, plus its background pump. Swapping in a real broker = replace these registrations
    /// with an <see cref="IIntegrationEventBus"/> adapter and a consumer host; nothing in Domain or Application changes.
    /// Settings: "Messaging:MaxDeliveryAttempts", "Messaging:RunPump" (false in tests, which call DrainAsync instead).
    /// </summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton(new MessageBusOptions { MaxDeliveryAttempts = configuration.GetValue("Messaging:MaxDeliveryAttempts", 5) });
        services.AddSingleton<InMemoryMessageBus>();
        services.AddSingleton<IIntegrationEventBus>(provider => provider.GetRequiredService<InMemoryMessageBus>());

        if (configuration.GetValue("Messaging:RunPump", true))
        {
            services.AddHostedService<MessageBusPump>();
        }

        return services;
    }
}

/// <summary>Hosts <see cref="InMemoryMessageBus.RunAsync"/> as a background service: the "consumer process" of the in-memory broker.</summary>
internal sealed class MessageBusPump(InMemoryMessageBus bus) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => bus.RunAsync(stoppingToken);
}
