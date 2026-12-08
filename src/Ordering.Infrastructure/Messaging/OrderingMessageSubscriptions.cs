using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Messaging;
using Shared.Contracts;
using Shared.Contracts.Inventory;
using Shared.Messaging;

namespace Ordering.Infrastructure.Messaging;

/// <summary>
/// What Ordering listens to. Each subscription says: "when the bus delivers this event, open a fresh scope (= a fresh
/// DbContext, one unit of work per message) and run it through the Application's integration-event pipeline (inbox check, handler)".
/// Ordering subscribes ONLY to the published contracts of other contexts, never to their internals.
/// </summary>
internal static class OrderingMessageSubscriptions
{
    public const string ConsumerName = "ordering";

    /// <summary>One <see cref="MessageSubscription"/> per event Ordering consumes. The bus collects every registered subscription.</summary>
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(provider => Subscribe<StockReservedIntegrationEvent>(provider.GetRequiredService<IServiceScopeFactory>()));
        services.AddSingleton(provider => Subscribe<StockReservationFailedIntegrationEvent>(provider.GetRequiredService<IServiceScopeFactory>()));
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
