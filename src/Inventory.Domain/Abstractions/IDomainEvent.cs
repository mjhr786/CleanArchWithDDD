namespace Inventory.Domain.Abstractions;

/// <summary>
/// A fact that already happened in the domain, named in the past tense (OrderSubmitted).
/// See docs/07-integration/bounded-context-integration.md.
/// Concrete events live in an ".Events" namespace next to the aggregate that raises them.
/// </summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
