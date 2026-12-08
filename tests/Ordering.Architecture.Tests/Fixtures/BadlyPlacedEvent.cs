using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. A domain event outside an ".Events" namespace.</summary>
public sealed record BadlyPlacedEvent(DateTimeOffset OccurredAt) : IDomainEvent;
