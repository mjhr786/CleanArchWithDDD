using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Ordering.Application.Abstractions;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Infrastructure.Health;

/// <summary>Thresholds for <see cref="OutboxLagHealthCheck"/> (configuration section "Outbox").</summary>
public sealed class OutboxHealthOptions
{
    /// <summary>The oldest unprocessed message is older than this: Degraded (still serving, but delivery is late).</summary>
    public TimeSpan DegradedAfter { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>...older than this: Unhealthy (integration events are effectively not leaving the system).</summary>
    public TimeSpan UnhealthyAfter { get; init; } = TimeSpan.FromMinutes(10);
}

/// <summary>
/// Readiness signal with BUSINESS meaning: how long has the oldest integration event been waiting in the outbox?
/// A process can answer HTTP perfectly while the poller is dead or a message is poisoned; orders then commit but
/// Inventory is never told (docs/06-presentation/observability.md).
/// Poison messages count too: they stay unprocessed, so their age keeps growing until somebody looks at them.
/// </summary>
public sealed class OutboxLagHealthCheck(OrderingDbContext dbContext, IClock clock, OutboxHealthOptions options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        DateTimeOffset? oldest;
        try
        {
            oldest = await dbContext.OutboxMessages.AsNoTracking()
                .Where(message => message.ProcessedOn == null)
                .OrderBy(message => message.OccurredOn)
                .Select(message => (DateTimeOffset?)message.OccurredOn)
                .FirstOrDefaultAsync(cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cannot even ask: that is "not ready". The exception text stays out of the (public) answer.
            return HealthCheckResult.Unhealthy("The outbox could not be read.");
        }

        if (oldest is null)
        {
            return HealthCheckResult.Healthy("The outbox is empty.");
        }

        var age = clock.UtcNow - oldest.Value;
        var data = new Dictionary<string, object> { ["oldestUnprocessedSeconds"] = Math.Round(age.TotalSeconds) };

        if (age >= options.UnhealthyAfter)
        {
            return HealthCheckResult.Unhealthy($"The oldest unprocessed outbox message is {age.TotalSeconds:F0}s old.", data: data);
        }

        return age >= options.DegradedAfter
            ? HealthCheckResult.Degraded($"The oldest unprocessed outbox message is {age.TotalSeconds:F0}s old.", data: data)
            : HealthCheckResult.Healthy("The outbox is keeping up.", data);
    }
}
