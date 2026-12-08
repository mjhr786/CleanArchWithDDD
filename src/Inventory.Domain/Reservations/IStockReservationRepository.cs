namespace Inventory.Domain.Reservations;

/// <summary>Repository port for <see cref="StockReservation"/> (same rules as <see cref="Stock.IStockItemRepository"/>).</summary>
public interface IStockReservationRepository
{
    Task<StockReservation?> GetByIdAsync(ReservationId id, CancellationToken cancellationToken);

    void Add(StockReservation reservation);
}
