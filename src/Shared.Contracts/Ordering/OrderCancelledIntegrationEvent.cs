namespace Shared.Contracts.Ordering;

/// <summary>
/// Ordering to Inventory: "this order will not be fulfilled; give back whatever you reserved for it". Sent for every
/// cancellation, including ones Ordering decided itself (reservation failed, timeout), because Inventory's release is
/// idempotent: releasing an order that holds nothing is a no-op.
/// </summary>
public sealed record OrderCancelledIntegrationEvent(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredOn,
    Guid OrderId,
    string Reason) : IntegrationEvent(EventId, CorrelationId, OccurredOn);
