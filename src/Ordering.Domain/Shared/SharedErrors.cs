using Ordering.Domain.Results;

namespace Ordering.Domain.Shared;

/// <summary>Expected failures when building the small value objects shared across the model.</summary>
public static class SharedErrors
{
    /// <summary>INV-ORD-02.</summary>
    public static readonly Error InvalidQuantity = new("InvalidQuantity", "Quantity must be greater than zero.");

    public static readonly Error NegativeAmount = new("NegativeAmount", "An amount of money cannot be negative.");

    public static readonly Error InvalidCurrency = new("InvalidCurrency", "A currency is a three-letter code such as USD.");

    public static readonly Error InvalidSku = new("InvalidSku", "A SKU is 3 to 32 letters, digits or dashes, starting with a letter or digit.");
}
