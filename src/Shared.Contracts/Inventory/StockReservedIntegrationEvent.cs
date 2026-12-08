namespace Shared.Contracts.Inventory;

/// <summary>Inventory to Ordering: "every line of this order is reserved". All lines or none: there is no partial success.</summary>
public sealed record StockReservedIntegrationEvent(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredOn,
    Guid OrderId,
    IReadOnlyList<ReservedLine> Lines) : IntegrationEvent(EventId, CorrelationId, OccurredOn);

/// <summary>One reserved line. Its own record (not Ordering's <c>OrderedLine</c>): each side of the contract owns its own shape.</summary>
public sealed record ReservedLine(string Sku, int Quantity);
