using Inventory.Domain.Stock;

namespace Inventory.Domain.Reservations;

/// <summary>
/// DOMAIN SERVICE: reserving for an order touches several <see cref="StockItem"/>s and one <see cref="StockReservation"/>, so no
/// single aggregate can do it alone. This is the one place that is allowed to change several aggregates, and it exists
/// only because everything happens in ONE database transaction of ONE bounded context (docs/08-decision-records/adr-0014-all-or-nothing-reservation.md).
/// <para>
/// <b>How all-or-nothing works (INV-INV-05):</b> two passes. Pass 1 only LOOKS at every line and returns a Failed reservation at
/// the first problem, having changed nothing. Pass 2 runs only when pass 1 found no problem and cannot fail. So there is never
/// a half-reserved state, not even in memory, and the unit of work's single commit makes the same promise for the database.
/// </para>
/// </summary>
public static class StockReservationService
{
    /// <summary>
    /// Reserves every requested line or none. <paramref name="items"/> holds the stock items that exist for the requested SKUs.
    /// The same SKU listed twice is treated as one line with the summed quantity.
    /// </summary>
    public static StockReservation Reserve(
        ReservationId id,
        IReadOnlyList<(Sku Sku, Quantity Quantity)> requested,
        IReadOnlyDictionary<Sku, StockItem> items,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(items);
        if (requested.Count == 0)
        {
            throw new ArgumentException("A reservation needs at least one line.", nameof(requested));
        }

        var wanted = requested
            .GroupBy(line => line.Sku)
            .Select(group => (Sku: group.Key, Quantity: Quantity.Create(group.Sum(line => line.Quantity.Value)).Value))
            .ToList();

        // Pass 1: look, do not touch.
        foreach (var (sku, quantity) in wanted)
        {
            if (!items.TryGetValue(sku, out var item))
            {
                return StockReservation.Rejected(id, ReservationFailure.UnknownSku, sku, now);
            }

            if (quantity.Value > item.Available)
            {
                return StockReservation.Rejected(id, ReservationFailure.InsufficientStock, sku, now);
            }
        }

        // Pass 2: cannot fail, because pass 1 just proved every line fits.
        foreach (var (sku, quantity) in wanted)
        {
            var reserved = items[sku].Reserve(quantity);
            if (reserved.IsFailure)
            {
                throw new InvalidOperationException($"Reserving {quantity} of {sku} failed after it was checked: {reserved.Error}. This is a bug.");
            }
        }

        return StockReservation.Held(id, wanted, now);
    }

    /// <summary>
    /// Gives a held reservation back. IDEMPOTENT: a reservation that is Failed or already Released holds nothing, so releasing
    /// it again is a successful no-op (the order may be cancelled twice, and messages arrive more than once). Returns whether
    /// anything was actually released.
    /// </summary>
    public static bool Release(StockReservation reservation, IReadOnlyDictionary<Sku, StockItem> items, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(items);

        if (reservation.Status != ReservationStatus.Reserved)
        {
            return false;
        }

        foreach (var line in reservation.Lines)
        {
            if (!items.TryGetValue(line.Sku, out var item) || item.Release(line.Quantity).IsFailure)
            {
                // A held reservation always has its stock reserved (INV-INV-06); anything else means the data is corrupt.
                throw new InvalidOperationException($"Reservation {reservation.Id} cannot give back {line.Quantity} of {line.Sku}. This is a bug.");
            }
        }

        return reservation.MarkReleased(now);
    }
}
