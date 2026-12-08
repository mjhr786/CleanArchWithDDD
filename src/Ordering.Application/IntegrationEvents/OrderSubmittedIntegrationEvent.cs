namespace Ordering.Application.IntegrationEvents;

/// <summary>Inventory reacts by reserving stock (policy P1 in docs/01-strategic-design/event-storming.md).</summary>
public sealed record OrderSubmittedIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId,
    Guid CustomerId,
    IReadOnlyList<OrderSubmittedLine> Lines,
    decimal TotalAmount,
    string Currency) : IIntegrationEvent;

public sealed record OrderSubmittedLine(string Sku, int Quantity);
