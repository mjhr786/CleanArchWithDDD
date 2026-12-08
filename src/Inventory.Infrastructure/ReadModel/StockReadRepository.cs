using Inventory.Application.Abstractions;
using Inventory.Application.Stock.Dtos;
using Inventory.Domain.Stock;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.ReadModel;

/// <summary>The read side: a no-tracking projection straight into a DTO. No <c>StockItem</c> is materialised, no invariant code runs.</summary>
public sealed class StockReadRepository(InventoryDbContext dbContext) : IStockReadRepository
{
    public async Task<StockLevelDto?> GetStockLevelAsync(string sku, CancellationToken cancellationToken)
    {
        var key = Sku.Create(sku);
        if (key.IsFailure)
        {
            return null; // not a valid SKU, so certainly not a stocked one
        }

        var wanted = new List<Sku> { key.Value };
        var row = await dbContext.StockItems
            .AsNoTracking()
            .Where(item => wanted.Contains(item.Id))
            .Select(item => new { item.Id, item.OnHand, item.Reserved })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : new StockLevelDto(row.Id.Value, row.OnHand, row.Reserved, row.OnHand - row.Reserved);
    }
}
