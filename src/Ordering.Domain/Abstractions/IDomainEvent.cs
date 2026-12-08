namespace Ordering.Domain.Abstractions;

/// <summary>
/// A fact that already happened in the domain, named in the past tense (OrderSubmitted).
/// See docs/01-strategic-design/event-storming.md.
/// Concrete events live in an ".Events" namespace next to the aggregate that raises them.
/// </summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
