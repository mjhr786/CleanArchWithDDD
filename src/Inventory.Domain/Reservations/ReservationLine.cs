using Inventory.Domain.Stock;

namespace Inventory.Domain.Reservations;

/// <summary>One SKU and how many units of it a reservation holds. Part of the <see cref="StockReservation"/> aggregate.</summary>
public sealed class ReservationLine
{
    /// <summary>For the persistence layer only.</summary>
    private ReservationLine()
    {
        Sku = default!;
        Quantity = default!;
    }

    internal ReservationLine(Sku sku, Quantity quantity)
    {
        Sku = sku;
        Quantity = quantity;
    }

    public Sku Sku { get; private set; }

    public Quantity Quantity { get; private set; }
}
