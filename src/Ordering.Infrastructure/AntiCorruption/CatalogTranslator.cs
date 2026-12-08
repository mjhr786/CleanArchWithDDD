using Microsoft.Extensions.Logging;
using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;

namespace Ordering.Infrastructure.AntiCorruption;

/// <summary>
/// THE ANTI-CORRUPTION LAYER. The Catalog speaks "ProductCode / UnitPriceCents / CurrencyIsoCode / IsActive"; Ordering
/// speaks <see cref="Sku"/>, <see cref="Money"/>, <see cref="Currency"/>. This class is the only place that knows both
/// languages. Everything that arrives is VALIDATED by our own value objects on the way in, so a sloppy Catalog (a code with
/// an underscore, a made-up currency) is stopped HERE and never reaches an order. If the Catalog renames "UnitPriceCents"
/// tomorrow, this file changes and nothing else does (docs/05-infrastructure/anti-corruption-layer.md).
/// </summary>
public sealed class CatalogTranslator(ILogger<CatalogTranslator> logger)
{
    /// <summary>Our view of the product, or null when the Catalog's data cannot be expressed in our language or the product is not for sale.</summary>
    public CatalogProduct? ToCatalogProduct(CatalogProductResponse external)
    {
        ArgumentNullException.ThrowIfNull(external);

        // Their "inactive" is our "not available": Ordering has no concept of a product that exists but cannot be sold.
        if (!external.IsActive)
        {
            return null;
        }

        // PROTECTION 1: their id is a string; ours is a strongly typed Guid.
        if (!Guid.TryParse(external.CatalogId, out var guid) || guid == Guid.Empty)
        {
            return Reject(external, "CatalogId is not a valid id");
        }

        // PROTECTION 2: their code goes through OUR Sku rules (format, normalisation).
        var sku = Sku.Create(external.ProductCode);
        if (sku.IsFailure)
        {
            return Reject(external, $"ProductCode '{external.ProductCode}' is not a valid SKU");
        }

        // PROTECTION 3: their ISO code becomes our Currency; their integer cents become our decimal Money.
        var currency = Currency.Create(external.CurrencyIsoCode);
        if (currency.IsFailure)
        {
            return Reject(external, $"CurrencyIsoCode '{external.CurrencyIsoCode}' is not a valid currency");
        }

        var price = Money.Create(external.UnitPriceCents / 100m, currency.Value);
        if (price.IsFailure)
        {
            return Reject(external, "UnitPriceCents is negative");
        }

        if (string.IsNullOrWhiteSpace(external.DisplayTitle))
        {
            return Reject(external, "DisplayTitle is empty");
        }

        return new CatalogProduct(new ProductId(guid), sku.Value, external.DisplayTitle.Trim(), price.Value);
    }

    private CatalogProduct? Reject(CatalogProductResponse external, string reason)
    {
        logger.LogWarning("Catalog product {CatalogId} was rejected by the anti-corruption layer: {Reason}", external.CatalogId, reason);
        return null;
    }
}
