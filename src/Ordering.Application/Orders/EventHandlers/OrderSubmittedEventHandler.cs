using Ordering.Application.Fulfillment;
using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.Orders.EventHandlers;

/// <summary>
/// Policy P1 (docs/01-strategic-design/event-storming.md): "when OrderSubmitted, Inventory reserves stock".
/// The handler only HANDS OVER to the process manager, which starts the fulfilment conversation and publishes the integration
/// event (the published contract is built there, by hand, so a refactoring of the domain event cannot change what other
/// teams see: docs/04-application-layer/domain-events-vs-integration-events.md). It runs inside the Submit transaction.
/// </summary>
public sealed class OrderSubmittedEventHandler(OrderFulfillmentProcess process) : IDomainEventHandler<OrderSubmitted>
{
    public Task HandleAsync(OrderSubmitted domainEvent, CancellationToken cancellationToken) =>
        process.StartAsync(domainEvent, cancellationToken);
}
