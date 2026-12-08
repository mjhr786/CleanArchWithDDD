using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Shared;

/// <summary>
/// A count of units the customer wants. Always greater than zero (INV-ORD-02): an invalid
/// Quantity cannot be constructed, so code that holds one never has to re-check.
/// (Inventory will have its own Quantity with different rules; see ubiquitous-language.md.)
/// </summary>
public sealed class Quantity : ValueObject
{
    private Quantity(int value)
    {
        Value = value;
    }

    public int Value { get; }

    public static Result<Quantity> Create(int value) =>
        value > 0
            ? Result.Success(new Quantity(value))
            : Result.Failure<Quantity>(SharedErrors.InvalidQuantity);

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
