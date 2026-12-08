using Ordering.Application.IntegrationEvents;

namespace Ordering.Infrastructure.Persistence.Outbox;

/// <summary>
/// Where the outbox processor delivers messages: a stand-in for a broker (RabbitMQ, Service Bus, Kafka). Delivery is
/// AT LEAST ONCE: the processor may deliver the same event twice (for example after a crash between "delivered" and
/// "marked processed"), so every consumer must be idempotent (docs/05-infrastructure/outbox-pattern.md).
/// </summary>
public interface IIntegrationEventBus
{
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
