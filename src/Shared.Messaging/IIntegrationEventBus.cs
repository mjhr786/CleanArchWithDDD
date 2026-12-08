using Shared.Contracts;

namespace Shared.Messaging;

/// <summary>
/// PORT: put an integration event on the bus. This is the ONLY thing a producer needs from a message broker, and the
/// seam where RabbitMQ / Azure Service Bus / Kafka would plug in (docs/07-integration/modular-monolith-vs-microservices.md).
/// <para>
/// <b>Guarantees (the contract every implementation, in-memory or real, gives):</b> delivery is AT LEAST ONCE and in NO
/// particular order. A consumer may see a message twice, and may see a later message before an earlier one. That is why
/// every consumer is idempotent (inbox) and tolerant of out-of-order messages (docs/07-integration/inbox-idempotency.md).
/// </para>
/// </summary>
public interface IIntegrationEventBus
{
    Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
