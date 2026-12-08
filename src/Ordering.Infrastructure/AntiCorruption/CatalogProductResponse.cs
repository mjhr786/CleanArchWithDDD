namespace Ordering.Infrastructure.AntiCorruption;

/// <summary>
/// The Catalog team's model, exactly as THEY publish it: their names, their units, their conventions. We do not choose
/// any of it and we do not let it spread: this type is used by <see cref="CatalogTranslator"/> and by nothing else
/// (docs/05-infrastructure/anti-corruption-layer.md).
/// </summary>
public sealed record CatalogProductResponse(
    string CatalogId,
    string ProductCode,
    string DisplayTitle,
    long UnitPriceCents,
    string CurrencyIsoCode,
    bool IsActive);
