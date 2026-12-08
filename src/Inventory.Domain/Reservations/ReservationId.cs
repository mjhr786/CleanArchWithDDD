namespace Inventory.Domain.Reservations;

/// <summary>
/// Identity of a <see cref="StockReservation"/>. By design it holds the SAME Guid as the order it serves: that is the business
/// key that links the two contexts (a plain value in the contract, never a reference to an Ordering type). One order, at most one
/// reservation, so asking for the same order twice finds the first answer instead of reserving twice.
/// </summary>
public readonly record struct ReservationId(Guid Value)
{
    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString();
}
