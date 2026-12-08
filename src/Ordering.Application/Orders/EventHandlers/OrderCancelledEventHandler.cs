using Ordering.Application.Abstractions;
using Ordering.Application.IntegrationEvents;
using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.Orders.EventHandlers;

/// <summary>Policy P4: "when OrderCancelled, Inventory releases any reservation". Same shape as <see cref="OrderSubmittedEventHandler"/>.</summary>
public sealed class OrderCancelledEventHandler(IIntegrationEventPublisher publisher) : IDomainEventHandler<OrderCancelled>
{
    public Task HandleAsync(OrderCancelled domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(
            new OrderCancelledIntegrationEvent(Guid.NewGuid(), domainEvent.OccurredAt, domainEvent.OrderId.Value, domainEvent.Reason),
            cancellationToken);
}
