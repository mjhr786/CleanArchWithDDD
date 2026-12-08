using System.Diagnostics;

namespace Ordering.Api.Observability;

/// <summary>
/// One "started" and one "finished" line per request, with the duration. Logs method, path and status ONLY: never the query
/// string, headers or bodies, because those can contain personal data or secrets (an address, an Idempotency-Key).
/// Health probes are logged at Debug so a load balancer polling every second does not drown real traffic.
/// </summary>
internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext http)
    {
        var level = http.Request.Path.StartsWithSegments("/health") ? LogLevel.Debug : LogLevel.Information;
        var started = Stopwatch.GetTimestamp();

        logger.Log(level, "HTTP {Method} {Path} started", http.Request.Method, http.Request.Path.Value);
        try
        {
            await next(http);
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            logger.Log(
                level,
                "HTTP {Method} {Path} finished with {StatusCode} in {ElapsedMilliseconds:F1} ms",
                http.Request.Method,
                http.Request.Path.Value,
                http.Response.StatusCode,
                elapsed.TotalMilliseconds);
        }
    }
}
