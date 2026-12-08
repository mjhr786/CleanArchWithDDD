using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>Correct shape: the rules must NOT flag this. Proves they are not simply failing everything.</summary>
public sealed class GoodAggregate(Guid id) : AggregateRoot<Guid>(id)
{
    private readonly List<string> _items = [];

    public string Name { get; private set; } = string.Empty;

    public IReadOnlyList<string> Items => _items;

    public void Rename(string name) => Name = name;

    public void Add(string item) => _items.Add(item);
}
