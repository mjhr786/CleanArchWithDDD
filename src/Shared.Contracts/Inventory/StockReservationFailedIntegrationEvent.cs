namespace Shared.Contracts.Inventory;

/// <summary>
/// Inventory to Ordering: "nothing was reserved for this order, and here is the machine-readable reason".
/// Ordering reacts by cancelling the order (compensation inside Ordering).
/// </summary>
public sealed record StockReservationFailedIntegrationEvent(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredOn,
    Guid OrderId,
    StockReservationFailureReason Reason,
    string? Sku) : IntegrationEvent(EventId, CorrelationId, OccurredOn);

/// <summary>
/// Why a reservation failed. Serialised by NAME (never by number), so adding a value later does not renumber the others.
/// A consumer must treat an unknown value as "failed for some reason".
/// </summary>
public enum StockReservationFailureReason
{
    InsufficientStock = 1,
    UnknownSku = 2,
}
