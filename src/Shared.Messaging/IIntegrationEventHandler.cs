using Shared.Contracts;

namespace Shared.Messaging;

/// <summary>
/// Reacts to an integration event from ANOTHER bounded context. Lives in the consumer's Application layer.
/// It is called at least once per message, so it must be safe to run again: the consumer's Application layer wraps it in an
/// inbox check that skips messages already handled (docs/07-integration/inbox-idempotency.md).
/// </summary>
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
