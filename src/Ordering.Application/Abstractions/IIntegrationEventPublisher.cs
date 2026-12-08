using Shared.Contracts;

namespace Ordering.Application.Abstractions;

/// <summary>
/// PORT: tell other bounded contexts that something happened (docs/04-application-layer/domain-events-vs-integration-events.md).
/// The adapter decides HOW (outbox table, then the bus). Application only says WHAT, using the published language
/// (<see cref="IntegrationEvent"/> in Shared.Contracts).
/// </summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
