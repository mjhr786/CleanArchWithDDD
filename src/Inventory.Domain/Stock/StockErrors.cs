using Inventory.Domain.Results;

namespace Inventory.Domain.Stock;

/// <summary>Expected failures of the stock model. The comments carry the invariant numbers used in tests and docs.</summary>
public static class StockErrors
{
    public static readonly Error InvalidSku = new("InvalidSku", "A SKU is 3 to 32 letters, digits or dashes, starting with a letter or digit.");

    /// <summary>INV-INV-02.</summary>
    public static readonly Error InvalidQuantity = new("InvalidQuantity", "A quantity must be greater than zero.");

    /// <summary>INV-INV-01.</summary>
    public static readonly Error InsufficientStock = new("InsufficientStock", "There is not enough available stock to reserve this quantity.");

    /// <summary>INV-INV-03.</summary>
    public static readonly Error ReleaseExceedsReserved = new("ReleaseExceedsReserved", "Cannot release more than is currently reserved.");

    /// <summary>INV-INV-04, at creation: available = onHand - reserved can never start negative.</summary>
    public static readonly Error NegativeOnHand = new("NegativeOnHand", "Units on hand cannot be negative.");

    public static readonly Error UnknownSku = new("UnknownSku", "Inventory does not stock this SKU.");
}
