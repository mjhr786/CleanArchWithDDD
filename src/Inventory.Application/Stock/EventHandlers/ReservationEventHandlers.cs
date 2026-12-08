using Inventory.Application.Abstractions;
using Inventory.Application.Messaging;
using Inventory.Domain.Reservations;
using Inventory.Domain.Reservations.Events;
using Shared.Contracts.Inventory;

namespace Inventory.Application.Stock.EventHandlers;

// Domain event (inside Inventory)  ->  integration event (the published contract).
// Both handlers run INSIDE the command's transaction (before the commit), so the outbox row exists if and only if the
// reservation record does. The translation is manual: the contract is a promise, the domain event is an implementation detail.

/// <summary>StockReserved (domain) becomes StockReservedIntegrationEvent for Ordering.</summary>
public sealed class StockReservedEventHandler(IIntegrationEventPublisher publisher, MessageContext context) : IDomainEventHandler<StockReserved>
{
    public Task HandleAsync(StockReserved domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(
            new StockReservedIntegrationEvent(
                Guid.NewGuid(),
                context.CorrelationId,
                domainEvent.OccurredAt,
                domainEvent.ReservationId.Value,
                domainEvent.Lines.Select(line => new ReservedLine(line.Sku.Value, line.Quantity.Value)).ToList()),
            cancellationToken);
}

/// <summary>StockReservationFailed (domain) becomes StockReservationFailedIntegrationEvent with a machine-readable reason.</summary>
public sealed class StockReservationFailedEventHandler(IIntegrationEventPublisher publisher, MessageContext context) : IDomainEventHandler<StockReservationFailed>
{
    public Task HandleAsync(StockReservationFailed domainEvent, CancellationToken cancellationToken) =>
        publisher.PublishAsync(
            new StockReservationFailedIntegrationEvent(
                Guid.NewGuid(),
                context.CorrelationId,
                domainEvent.OccurredAt,
                domainEvent.ReservationId.Value,
                domainEvent.Reason switch
                {
                    ReservationFailure.UnknownSku => StockReservationFailureReason.UnknownSku,
                    _ => StockReservationFailureReason.InsufficientStock,
                },
                domainEvent.Sku.Value),
            cancellationToken);
}
