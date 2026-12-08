using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Shared;

/// <summary>
/// An ISO-4217-style currency code. A value object: "USD" equals "USD" wherever it came from.
/// We validate the shape only; a real system would validate against the ISO list.
/// </summary>
public sealed class Currency : ValueObject
{
    public static readonly Currency Usd = new("USD");
    public static readonly Currency Eur = new("EUR");
    public static readonly Currency Gbp = new("GBP");

    private Currency(string code)
    {
        Code = code;
    }

    public string Code { get; }

    /// <summary>Input like "usd" comes from outside, so a bad value is an expected failure, not an exception.</summary>
    public static Result<Currency> Create(string? code)
    {
        var normalized = code?.Trim().ToUpperInvariant();
        if (normalized is not { Length: 3 } || !normalized.All(char.IsAsciiLetterUpper))
        {
            return Result.Failure<Currency>(SharedErrors.InvalidCurrency);
        }

        return Result.Success(new Currency(normalized));
    }

    public override string ToString() => Code;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Code;
    }
}
