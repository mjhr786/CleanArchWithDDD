using Inventory.Application.Abstractions;
using Inventory.Application.Messaging.Decorators;
using Shared.Contracts;
using Shared.Messaging;

namespace Inventory.Application.Messaging;

/// <summary>
/// What happens to an incoming integration event: look up the (single) handler for it and wrap it in the inbox check. The
/// consumer's Infrastructure calls this once per delivery, inside a fresh scope (one delivery = one unit of work).
/// One handler per event type per context, on purpose: the inbox records the MESSAGE as handled, so a second handler would be skipped.
/// </summary>
public static class IntegrationEventPipeline
{
    public static Task HandleAsync<TEvent>(IServiceProvider scopedServices, TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(scopedServices);

        var handler = scopedServices.GetRequired<IIntegrationEventHandler<TEvent>>();
        var wrapped = new InboxIntegrationEventHandler<TEvent>(
            handler,
            scopedServices.GetRequired<IInbox>(),
            scopedServices.GetRequired<IClock>(),
            scopedServices.GetRequired<IApplicationLogger>(),
            scopedServices.GetRequired<MessageContext>());

        return wrapped.HandleAsync(integrationEvent, cancellationToken);
    }
}
