using System.Text.RegularExpressions;
using Inventory.Domain.Abstractions;
using Inventory.Domain.Results;

namespace Inventory.Domain.Stock;

/// <summary>
/// Inventory's OWN Sku: the identity of a <see cref="StockItem"/>. Ordering has a class with the same name and the same format
/// rule; the two share no code on purpose. If Ordering ever allows longer SKUs, Inventory is not forced to change in the same
/// release: the contract between them carries a plain string, and each side parses it with its own rules
/// (docs/07-integration/bounded-context-integration.md, "What we deliberately duplicated").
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
            return Result.Failure<Sku>(StockErrors.InvalidSku);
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
