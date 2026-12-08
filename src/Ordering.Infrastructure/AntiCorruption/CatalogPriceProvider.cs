using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.AntiCorruption;

/// <summary>Adapter for <see cref="ICatalogPriceProvider"/>: call the Catalog, translate the answer, hand Ordering only its own types.</summary>
public sealed class CatalogPriceProvider(ICatalogHttpClient catalogClient, CatalogTranslator translator) : ICatalogPriceProvider
{
    public async Task<CatalogProduct?> FindAsync(ProductId productId, CancellationToken cancellationToken)
    {
        var external = await catalogClient.GetProductAsync(productId.Value.ToString("D"), cancellationToken);
        return external is null ? null : translator.ToCatalogProduct(external);
    }
}
