using Ordering.Application.Health;

namespace Ordering.Api.Endpoints;

internal static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/health", async (SystemHealthChecker checker, CancellationToken cancellationToken) =>
        {
            var report = await checker.CheckAsync(cancellationToken);

            // The endpoint only translates: Application decides the status, HTTP shapes the response.
            var body = new HealthResponse(report.Status.ToString(), report.DatabaseAvailable);
            return report.Status == HealthStatus.Healthy
                ? Results.Ok(body)
                : Results.Json(body, statusCode: StatusCodes.Status503ServiceUnavailable);
        })
        .WithName("Health");

        return routes;
    }

    private sealed record HealthResponse(string Status, bool Database);
}
