namespace Inventory.Domain.Abstractions;

/// <summary>
/// Base class for immutable objects defined entirely by their values (Money, Quantity, Sku).
/// Two value objects are equal when all their equality components are equal.
/// Value objects are created valid and can never become invalid: they have no setters.
/// </summary>
public abstract class ValueObject : IEquatable<ValueObject>
{
    /// <summary>The values that define equality, in a stable order.</summary>
    protected abstract IEnumerable<object?> GetEqualityComponents();

    public bool Equals(ValueObject? other)
    {
        if (other is null || GetType() != other.GetType())
        {
            return false;
        }

        return GetEqualityComponents().SequenceEqual(other.GetEqualityComponents());
    }

    public override bool Equals(object? obj) => obj is ValueObject other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var component in GetEqualityComponents())
        {
            hash.Add(component);
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(ValueObject? left, ValueObject? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(ValueObject? left, ValueObject? right) => !(left == right);
}
