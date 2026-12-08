namespace Shared.Contracts.Ordering;

/// <summary>
/// Ordering to Inventory: "a customer committed to this order; please reserve these quantities".
/// Only what Inventory needs (sku + quantity). No prices, no customer, no Ordering types: Inventory has no use for them and
/// every extra field is one more thing that cannot change without a new version (docs/07-integration/bounded-context-integration.md).
/// </summary>
public sealed record OrderSubmittedIntegrationEvent(
    Guid EventId,
    Guid CorrelationId,
    DateTimeOffset OccurredOn,
    Guid OrderId,
    IReadOnlyList<OrderedLine> Lines) : IntegrationEvent(EventId, CorrelationId, OccurredOn);

/// <summary>One line of a submitted order. Plain strings and numbers: the contract does not know what a Sku "is".</summary>
public sealed record OrderedLine(string Sku, int Quantity);
