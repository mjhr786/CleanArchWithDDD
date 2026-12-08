namespace Ordering.Application.IntegrationEvents;

/// <summary>
/// A published contract for OTHER bounded contexts. Primitives only, stable names, never an internal domain type.
/// <see cref="EventId"/> lets consumers detect duplicates (delivery is at-least-once in any real broker).
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }
}
