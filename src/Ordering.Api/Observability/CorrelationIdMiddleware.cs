namespace Ordering.Api.Observability;

/// <summary>
/// First middleware in the pipeline. Accepts the caller's X-Correlation-ID (so one id follows a business operation across
/// services) or makes one, then puts it in: HttpContext.Items (for ProblemDetails), the response header, and the log scope
/// (so EVERY log line of the request carries it without anyone passing it around).
/// A caller-supplied value is only trusted if it is short and made of safe characters: it ends up in logs and headers.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext http)
    {
        var supplied = http.Request.Headers[CorrelationId.HeaderName].ToString();
        var id = IsAcceptable(supplied) ? supplied : Guid.NewGuid().ToString("N");

        http.Items[CorrelationId.ItemKey] = id;
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[CorrelationId.HeaderName] = id;
            return Task.CompletedTask;
        });

        using (logger.BeginScope("CorrelationId:{CorrelationId}", id))
        {
            await next(http);
        }
    }

    private static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= MaxLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
