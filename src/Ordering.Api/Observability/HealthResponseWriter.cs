using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Ordering.Api.Observability;

/// <summary>
/// JSON body for the health endpoints. Reports names, statuses and the check's own (safe) description. Exception details are
/// deliberately NOT written: health endpoints are usually reachable by infrastructure, sometimes by everyone.
/// </summary>
internal static class HealthResponseWriter
{
    public static Task WriteAsync(HttpContext http, HealthReport report)
    {
        http.Response.ContentType = "application/json";
        var body = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                // A check that THREW has the exception message as its description (a SQL error, a path...). Never publish that.
                description = entry.Value.Exception is null ? entry.Value.Description : "The check failed. See the server log.",
                data = entry.Value.Data,
            }),
        };
        return http.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
