using Inventory.Domain.Reservations;
using Inventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.Repositories;

/// <summary>Adapter for <see cref="IStockItemRepository"/>: whole aggregates in, whole aggregates out, never a queryable, never saves.</summary>
public sealed class StockItemRepository(InventoryDbContext dbContext) : IStockItemRepository
{
    public async Task<StockItem?> GetByIdAsync(Sku sku, CancellationToken cancellationToken) =>
        (await GetManyAsync([sku], cancellationToken)).GetValueOrDefault(sku);

    public async Task<IReadOnlyDictionary<Sku, StockItem>> GetManyAsync(IReadOnlyCollection<Sku> skus, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skus);

        // EF converts each Sku to its string column value on the way to SQL ("WHERE Sku IN (...)"): the repository speaks
        // domain types, the converter (SkuConverter) is the only place that knows the column is text.
        var wanted = skus.ToList();
        var items = await dbContext.StockItems
            .Where(item => wanted.Contains(item.Id))
            .ToListAsync(cancellationToken);

        return items.ToDictionary(item => item.Id);
    }

    public void Add(StockItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        dbContext.StockItems.Add(item);
    }
}

/// <summary>Adapter for <see cref="IStockReservationRepository"/>. The reservation comes back with its lines (they are part of the aggregate).</summary>
public sealed class StockReservationRepository(InventoryDbContext dbContext) : IStockReservationRepository
{
    public Task<StockReservation?> GetByIdAsync(ReservationId id, CancellationToken cancellationToken) =>
        dbContext.StockReservations.FirstOrDefaultAsync(reservation => reservation.Id == id, cancellationToken);

    public void Add(StockReservation reservation)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        dbContext.StockReservations.Add(reservation);
    }
}
