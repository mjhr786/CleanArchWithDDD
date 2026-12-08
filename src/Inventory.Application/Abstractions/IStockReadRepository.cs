using Inventory.Application.Stock.Dtos;

namespace Inventory.Application.Abstractions;

/// <summary>PORT for queries: answers straight into DTOs and never loads an aggregate (same rule as Ordering's read side).</summary>
public interface IStockReadRepository
{
    Task<StockLevelDto?> GetStockLevelAsync(string sku, CancellationToken cancellationToken);
}
