using Ordering.Domain.Abstractions;

namespace Ordering.Domain.UnitTests.Abstractions;

public class ValueObjectTests
{
    private sealed class Point(int x, int y) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return x;
            yield return y;
        }
    }

    private sealed class OtherPoint(int x, int y) : ValueObject
    {
        protected override IEnumerable<object?> GetEqualityComponents()
        {
            yield return x;
            yield return y;
        }
    }

    [Fact]
    public void Value_objects_with_same_values_are_equal()
    {
        (new Point(1, 2) == new Point(1, 2)).Should().BeTrue();
    }

    [Fact]
    public void Value_objects_with_different_values_are_not_equal()
    {
        (new Point(1, 2) != new Point(2, 1)).Should().BeTrue();
    }

    [Fact]
    public void Value_objects_of_different_types_are_not_equal_even_with_same_values()
    {
        new Point(1, 2).Equals(new OtherPoint(1, 2)).Should().BeFalse();
    }

    [Fact]
    public void Equal_value_objects_have_equal_hash_codes()
    {
        new Point(1, 2).GetHashCode().Should().Be(new Point(1, 2).GetHashCode());
    }
}
