using Ordering.Domain.Abstractions;

namespace Ordering.Domain.UnitTests.Abstractions;

public class EntityTests
{
    private sealed class Thing(Guid id, string label) : Entity<Guid>(id)
    {
        public string Label { get; } = label;
    }

    private sealed class OtherThing(Guid id) : Entity<Guid>(id);

    [Fact]
    public void Entities_with_same_id_are_equal_even_if_other_values_differ()
    {
        var id = Guid.NewGuid();

        new Thing(id, "a").Should().Be(new Thing(id, "b"));
    }

    [Fact]
    public void Entities_with_different_ids_are_not_equal()
    {
        new Thing(Guid.NewGuid(), "a").Should().NotBe(new Thing(Guid.NewGuid(), "a"));
    }

    [Fact]
    public void Entities_of_different_types_are_not_equal_even_with_same_id()
    {
        var id = Guid.NewGuid();

        new Thing(id, "a").Equals(new OtherThing(id)).Should().BeFalse();
    }

    [Fact]
    public void Equal_entities_have_equal_hash_codes()
    {
        var id = Guid.NewGuid();

        new Thing(id, "a").GetHashCode().Should().Be(new Thing(id, "b").GetHashCode());
    }

    [Fact]
    public void Entity_is_not_equal_to_null()
    {
        new Thing(Guid.NewGuid(), "a").Equals(null).Should().BeFalse();
    }
}
