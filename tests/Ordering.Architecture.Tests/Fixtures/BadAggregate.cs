using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. Proves the "no mutable collections" rule can fail.</summary>
public sealed class BadAggregate(Guid id) : AggregateRoot<Guid>(id)
{
    public List<string> AsList { get; } = [];

    public IList<int> AsIList { get; } = [];

    public string[] AsArray { get; } = [];

    public Dictionary<string, int> AsDictionary { get; } = [];

    public HashSet<int> LeakedByMethod() => [];
}
