using Inventory.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shared.Contracts;
using Shared.Contracts.Ordering;
using Shared.Messaging;

namespace Inventory.Infrastructure.Messaging;

/// <summary>
/// What Inventory listens to: only the published contracts of Ordering. Each delivery gets a fresh scope (a fresh DbContext, one
/// unit of work per message) and goes through the Application's integration-event pipeline (inbox check, handler).
/// </summary>
internal static class InventoryMessageSubscriptions
{
    public const string ConsumerName = "inventory";

    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => Subscribe<OrderSubmittedIntegrationEvent>(provider.GetRequiredService<IServiceScopeFactory>()));
        services.AddSingleton(provider => Subscribe<OrderCancelledIntegrationEvent>(provider.GetRequiredService<IServiceScopeFactory>()));
    }

    private static MessageSubscription Subscribe<TEvent>(IServiceScopeFactory scopeFactory)
        where TEvent : IntegrationEvent =>
        MessageSubscription.For<TEvent>(
            ConsumerName,
            async (integrationEvent, cancellationToken) =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await IntegrationEventPipeline.HandleAsync(scope.ServiceProvider, integrationEvent, cancellationToken);
            });
}
