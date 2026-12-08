using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Fixtures.Events;

/// <summary>Correct placement: the rule must NOT flag this.</summary>
public sealed record WellPlacedEvent(DateTimeOffset OccurredAt) : IDomainEvent;
