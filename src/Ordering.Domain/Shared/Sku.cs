using System.Text.RegularExpressions;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Domain.Shared;

/// <summary>
/// Stock keeping unit: the business key of a product variant ("TSHIRT-RED-M").
/// Normalised to upper case so "tshirt-red-m" and "TSHIRT-RED-M" are the same SKU.
/// </summary>
public sealed partial class Sku : ValueObject
{
    private Sku(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<Sku> Create(string? value)
    {
        var normalized = value?.Trim().ToUpperInvariant();
        if (normalized is null || !SkuPattern().IsMatch(normalized))
        {
            return Result.Failure<Sku>(SharedErrors.InvalidSku);
        }

        return Result.Success(new Sku(normalized));
    }

    public override string ToString() => Value;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    [GeneratedRegex("^[A-Z0-9][A-Z0-9-]{2,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex SkuPattern();
}
