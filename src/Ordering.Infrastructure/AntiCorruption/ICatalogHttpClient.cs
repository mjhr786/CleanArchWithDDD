namespace Ordering.Infrastructure.AntiCorruption;

/// <summary>
/// The shape of the Catalog's HTTP API as seen from here: "GET /products/{id}" returning the Catalog's own DTO, or 404.
/// Declared as an interface so this phase needs no network: <see cref="InMemoryCatalogHttpClient"/> fakes it, and a real
/// <c>HttpClient</c>-based implementation can replace it without touching anything else.
/// </summary>
public interface ICatalogHttpClient
{
    /// <summary>The Catalog's product, or null when the Catalog answered "not found".</summary>
    Task<CatalogProductResponse?> GetProductAsync(string catalogId, CancellationToken cancellationToken);
}
