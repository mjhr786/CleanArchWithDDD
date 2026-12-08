using Ordering.Application.Fulfillment;
using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.Orders.EventHandlers;

/// <summary>Policy P4: "when OrderCancelled, Inventory releases any reservation". Handed to the process manager, like <see cref="OrderSubmittedEventHandler"/>.</summary>
public sealed class OrderCancelledEventHandler(OrderFulfillmentProcess process) : IDomainEventHandler<OrderCancelled>
{
    public Task HandleAsync(OrderCancelled domainEvent, CancellationToken cancellationToken) =>
        process.OnOrderCancelledAsync(domainEvent, cancellationToken);
}
