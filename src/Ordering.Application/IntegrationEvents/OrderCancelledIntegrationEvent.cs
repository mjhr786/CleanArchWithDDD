namespace Ordering.Application.IntegrationEvents;

/// <summary>Inventory releases any reservation (policy P4 in docs/01-strategic-design/event-storming.md).</summary>
public sealed record OrderCancelledIntegrationEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId,
    string Reason) : IIntegrationEvent;
