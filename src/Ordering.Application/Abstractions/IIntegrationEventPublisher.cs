using Ordering.Application.IntegrationEvents;

namespace Ordering.Application.Abstractions;

/// <summary>
/// PORT: tell other bounded contexts that something happened (docs/04-application-layer/domain-events-vs-integration-events.md).
/// The adapter decides HOW (in-memory bus, outbox table, message broker). Application only says WHAT.
/// </summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
