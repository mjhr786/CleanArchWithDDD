namespace Inventory.Domain.Stock;

/// <summary>
/// Repository port for <see cref="StockItem"/>, defined in the Domain like Ordering's (ADR-0006). It hands out aggregates and
/// takes new ones; it never saves and never returns a queryable.
/// </summary>
public interface IStockItemRepository
{
    Task<StockItem?> GetByIdAsync(Sku sku, CancellationToken cancellationToken);

    /// <summary>The items that exist for these SKUs, keyed by SKU. A SKU Inventory does not stock is simply absent.</summary>
    Task<IReadOnlyDictionary<Sku, StockItem>> GetManyAsync(IReadOnlyCollection<Sku> skus, CancellationToken cancellationToken);

    void Add(StockItem item);
}
