namespace Ordering.Api.Observability;

/// <summary>Reads the correlation id that <see cref="CorrelationIdMiddleware"/> stored for this request.</summary>
internal static class CorrelationId
{
    public const string HeaderName = "X-Correlation-ID";
    internal const string ItemKey = "Ordering.CorrelationId";

    public static string Get(HttpContext http) =>
        http.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : http.TraceIdentifier;
}
