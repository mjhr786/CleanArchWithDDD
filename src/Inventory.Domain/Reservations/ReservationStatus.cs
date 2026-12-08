namespace Inventory.Domain.Reservations;

public enum ReservationStatus
{
    /// <summary>Every line is held for the order.</summary>
    Reserved = 1,

    /// <summary>Nothing was reserved (not enough stock, or an unknown SKU). The record exists so a repeat request gets the same answer.</summary>
    Failed = 2,

    /// <summary>It was reserved, and has been given back.</summary>
    Released = 3,
}

/// <summary>Why a reservation failed.</summary>
public enum ReservationFailure
{
    None = 0,
    InsufficientStock = 1,
    UnknownSku = 2,
}
