using Microsoft.Extensions.Diagnostics.HealthChecks;
using Ordering.Application.Abstractions;

namespace Ordering.Infrastructure.Health;

/// <summary>Readiness: can we reach the database at all? Uses the <see cref="IDatabaseProbe"/> port, so it is provider-neutral.</summary>
public sealed class DatabaseHealthCheck(IDatabaseProbe probe) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await probe.IsAvailableAsync(cancellationToken)
                ? HealthCheckResult.Healthy("The database is reachable.")
                : HealthCheckResult.Unhealthy("The database is not reachable.");
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Never put the exception text in the result: this answer is public. It is logged by the health check service.
            return HealthCheckResult.Unhealthy("The database check failed.");
        }
    }
}
