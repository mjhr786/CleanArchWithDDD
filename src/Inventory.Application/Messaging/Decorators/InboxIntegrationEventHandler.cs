using Inventory.Application.Abstractions;
using Shared.Contracts;
using Shared.Messaging;

namespace Inventory.Application.Messaging.Decorators;

/// <summary>
/// The IDEMPOTENT CONSUMER: "have I already handled this message id?" If so, do nothing. If not, remember the id (the unit of
/// work saves it in the same transaction as the handler's changes) and let the handler run
/// (docs/07-integration/inbox-idempotency.md).
/// <para>
/// The check here is only the fast path. Two copies of the same message handled at the same moment can both pass it; the
/// primary key on the inbox table lets exactly one commit succeed, and the other gets
/// <see cref="Errors.ApplicationErrors.DuplicateMessage"/>, which <c>EnsureHandled</c> treats as "already done".
/// </para>
/// </summary>
public sealed class InboxIntegrationEventHandler<TEvent>(
    IIntegrationEventHandler<TEvent> inner,
    IInbox inbox,
    IClock clock,
    IApplicationLogger logger,
    MessageContext messageContext) : IIntegrationEventHandler<TEvent>
    where TEvent : IntegrationEvent
{
    public async Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (await inbox.HasProcessedAsync(integrationEvent.EventId, cancellationToken))
        {
            logger.Information("Message {MessageId} ({MessageType}) was already handled; ignoring the duplicate", integrationEvent.EventId, typeof(TEvent).Name);
            return;
        }

        messageContext.CorrelationId = integrationEvent.CorrelationId;
        inbox.Record(integrationEvent.EventId, typeof(TEvent).Name, clock.UtcNow);
        await inner.HandleAsync(integrationEvent, cancellationToken);
    }
}
