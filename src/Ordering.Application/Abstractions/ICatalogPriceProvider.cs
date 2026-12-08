using Ordering.Domain.Orders;
using Ordering.Domain.Shared;

namespace Ordering.Application.Abstractions;

/// <summary>What Ordering needs to know about a product at the moment a line is added. Already translated into our own types.</summary>
public sealed record CatalogProduct(ProductId ProductId, Sku Sku, string Name, Money UnitPrice);

/// <summary>
/// PORT (anti-corruption seam): Ordering does not own prices, the Catalog context does. The client never sends a
/// price (it could lie); the handler asks this port and the order stores the answer as a snapshot (INV-ORD-08).
/// The adapter translates the Catalog's model into <see cref="CatalogProduct"/>, so Catalog vocabulary never enters Ordering.
/// </summary>
public interface ICatalogPriceProvider
{
    /// <summary>The current product data, or null when the catalog does not know the product (or it is not for sale).</summary>
    Task<CatalogProduct?> FindAsync(ProductId productId, CancellationToken cancellationToken);
}
