namespace Inventory.Application.Stock.Dtos;

/// <summary>What a query returns about one SKU. Plain data: no domain type leaves the Application layer.</summary>
public sealed record StockLevelDto(string Sku, int OnHand, int Reserved, int Available);

/// <summary>The answer to "reserve stock for this order": reserved, or failed and why. Both are normal outcomes, not errors.</summary>
public sealed record ReservationOutcomeDto(Guid OrderId, string Status, string? FailureReason, string? FailedSku);
