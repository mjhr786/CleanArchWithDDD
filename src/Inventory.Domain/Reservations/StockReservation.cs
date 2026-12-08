using Inventory.Domain.Abstractions;
using Inventory.Domain.Reservations.Events;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Reservations;

/// <summary>
/// "What did we promise to ONE order?" The record that makes reservation all-or-nothing, repeatable and undoable:
/// <list type="bullet">
/// <item><b>Repeatable:</b> the id is the order's id, so a second request for the same order finds this record (INV-INV-07).</item>
/// <item><b>Undoable:</b> it knows exactly which lines to give back when the order is cancelled (INV-INV-06).</item>
/// <item><b>All-or-nothing (INV-INV-05):</b> it is created by <see cref="StockReservationService"/>, which checks every line before
/// it changes any stock. A failed reservation is also stored (status Failed, no lines) so the answer never changes.</item>
/// </list>
/// Only <see cref="StockReservationService"/> creates and releases reservations, because doing either also changes
/// <see cref="StockItem"/>s. That is the deliberate "two aggregates in one transaction" exception of ADR-0014.
/// </summary>
public sealed class StockReservation : AggregateRoot<ReservationId>
{
    private readonly List<ReservationLine> _lines = [];

    /// <summary>For the persistence layer only.</summary>
    private StockReservation()
        : base(default)
    {
    }

    private StockReservation(ReservationId id, ReservationStatus status, DateTimeOffset now)
        : base(id)
    {
        Status = status;
        CreatedOn = now;
    }

    public ReservationStatus Status { get; private set; }

    public ReservationFailure Failure { get; private set; }

    /// <summary>The SKU that caused a failure, when there is one.</summary>
    public Sku? FailedSku { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }

    public IReadOnlyCollection<ReservationLine> Lines => _lines.AsReadOnly();

    internal static StockReservation Held(ReservationId id, IEnumerable<(Sku Sku, Quantity Quantity)> lines, DateTimeOffset now)
    {
        var reservation = new StockReservation(id, ReservationStatus.Reserved, now);
        reservation._lines.AddRange(lines.Select(line => new ReservationLine(line.Sku, line.Quantity)));
        reservation.Raise(new StockReserved(id, reservation._lines.Select(line => new ReservedStock(line.Sku, line.Quantity)).ToList(), now));
        return reservation;
    }

    internal static StockReservation Rejected(ReservationId id, ReservationFailure failure, Sku failedSku, DateTimeOffset now)
    {
        var reservation = new StockReservation(id, ReservationStatus.Failed, now)
        {
            Failure = failure,
            FailedSku = failedSku,
        };
        reservation.Raise(new StockReservationFailed(id, failure, failedSku, now));
        return reservation;
    }

    /// <summary>Marks a held reservation as given back. Returns false (and does nothing) when there is nothing to give back.</summary>
    internal bool MarkReleased(DateTimeOffset now)
    {
        if (Status != ReservationStatus.Reserved)
        {
            return false;
        }

        Status = ReservationStatus.Released;
        Raise(new StockReleased(Id, _lines.Select(line => new ReservedStock(line.Sku, line.Quantity)).ToList(), now));
        return true;
    }
}
