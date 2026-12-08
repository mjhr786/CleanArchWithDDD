using Shared.Contracts;

namespace Inventory.Application.Abstractions;

/// <summary>PORT: tell other contexts what happened, in the published language. The adapter writes to Inventory's OWN outbox table.</summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
