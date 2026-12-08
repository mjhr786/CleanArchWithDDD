using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Shared;

/// <summary>
/// An amount in a currency. Immutable, never negative, rounded to 2 decimals (a simplification:
/// real currencies differ, e.g. JPY has none). Arithmetic across currencies is meaningless, so it THROWS:
/// callers (the Order) must check the currency first and return a business error. Reaching the throw is a bug.
/// </summary>
public sealed class Money : ValueObject
{
    private const int DecimalPlaces = 2;

    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public static Result<Money> Create(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return amount < 0
            ? Result.Failure<Money>(SharedErrors.NegativeAmount)
            : Result.Success(new Money(Round(amount), currency));
    }

    public static Money Zero(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return new Money(0m, currency);
    }

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    /// <summary>Money cannot go negative, so subtracting more than we have is a caller bug.</summary>
    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        if (other.Amount > Amount)
        {
            throw new InvalidOperationException($"Cannot subtract {other} from {this}: money cannot be negative.");
        }

        return new Money(Amount - other.Amount, Currency);
    }

    public Money Multiply(Quantity quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        return new Money(Round(Amount * quantity.Value), Currency);
    }

    /// <summary>Multiply by a rate (for example 0.05 for a 5% discount).</summary>
    public Money Multiply(decimal factor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(factor);
        return new Money(Round(Amount * factor), Currency);
    }

    public bool IsGreaterThan(Money other)
    {
        EnsureSameCurrency(other);
        return Amount > other.Amount;
    }

    public static Money operator +(Money left, Money right) => left.Add(right);

    public static Money operator -(Money left, Money right) => left.Subtract(right);

    public override string ToString() =>
        $"{Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} {Currency}";

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Amount;
        yield return Currency;
    }

    private static decimal Round(decimal amount) => Math.Round(amount, DecimalPlaces, MidpointRounding.AwayFromZero);

    private void EnsureSameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Currency != Currency)
        {
            throw new InvalidOperationException($"Cannot combine {Currency} with {other.Currency}.");
        }
    }
}
