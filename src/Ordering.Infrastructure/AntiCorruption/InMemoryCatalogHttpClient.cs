namespace Ordering.Infrastructure.AntiCorruption;

/// <summary>
/// A fake Catalog so the application runs end to end with nothing external. It answers in the Catalog's vocabulary
/// (cents, ISO codes, an "IsActive" flag), which is the whole point: the translator has real work to do.
/// </summary>
public sealed class InMemoryCatalogHttpClient : ICatalogHttpClient
{
    private readonly Dictionary<string, CatalogProductResponse> _products;

    public InMemoryCatalogHttpClient(IEnumerable<CatalogProductResponse> products)
    {
        ArgumentNullException.ThrowIfNull(products);
        _products = products.ToDictionary(product => product.CatalogId, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Demo data with stable ids, so the same products exist on every run.</summary>
    public static IReadOnlyList<CatalogProductResponse> DemoProducts { get; } =
    [
        new("11111111-1111-1111-1111-111111111111", "TSHIRT-BLUE-M", "Blue T-Shirt (M)", 1999, "USD", true),
        new("22222222-2222-2222-2222-222222222222", "MUG-WHITE", "White Mug", 850, "USD", true),
        new("33333333-3333-3333-3333-333333333333", "POSTER-RETIRED", "Retired Poster", 1200, "USD", false),
        new("44444444-4444-4444-4444-444444444444", "BOOK-EUR", "Paperback Book", 1500, "EUR", true),
    ];

    public static InMemoryCatalogHttpClient WithDemoProducts() => new(DemoProducts);

    public Task<CatalogProductResponse?> GetProductAsync(string catalogId, CancellationToken cancellationToken) =>
        Task.FromResult(_products.GetValueOrDefault(catalogId));
}
