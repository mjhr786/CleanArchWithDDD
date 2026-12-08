using Ordering.Application.Abstractions;
using Ordering.Application.IntegrationEvents;
using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.Orders.EventHandlers;

/// <summary>
/// Policy P1 (docs/01-strategic-design/event-storming.md): "when OrderSubmitted, Inventory reserves stock".
/// Translates the internal domain event into the published contract and hands it to the publisher port.
/// The translation is manual on purpose: the integration event is a promise to other teams and must not change just
/// because the domain model was refactored (docs/04-application-layer/domain-events-vs-integration-events.md).
/// </summary>
public sealed class OrderSubmittedEventHandler(IIntegrationEventPublisher publisher) : IDomainEventHandler<OrderSubmitted>
{
    public Task HandleAsync(OrderSubmitted domainEvent, CancellationToken cancellationToken)
    {
        var integrationEvent = new OrderSubmittedIntegrationEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: domainEvent.OccurredAt,
            OrderId: domainEvent.OrderId.Value,
            CustomerId: domainEvent.CustomerId.Value,
            Lines: domainEvent.Lines.Select(line => new OrderSubmittedLine(line.Sku.Value, line.Quantity.Value)).ToList(),
            TotalAmount: domainEvent.Total.Amount,
            Currency: domainEvent.Total.Currency.Code);

        return publisher.PublishAsync(integrationEvent, cancellationToken);
    }
}
