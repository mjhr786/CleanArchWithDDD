using Inventory.Domain.Abstractions;
using Inventory.Domain.Results;

namespace Inventory.Domain.Stock;

/// <summary>
/// A number of units to move: reserve, release or add. Always greater than zero (INV-INV-02). Inventory's own type, not
/// Ordering's: Ordering's Quantity means "what a customer wants" and has its own rules; this one means "a stock movement".
/// (How many units are ON HAND is a plain count that may be zero; only a MOVEMENT must be positive.)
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
            : Result.Failure<Quantity>(StockErrors.InvalidQuantity);

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
