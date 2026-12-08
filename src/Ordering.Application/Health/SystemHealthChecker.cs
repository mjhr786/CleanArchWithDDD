using Ordering.Application.Abstractions;

namespace Ordering.Application.Health;

/// <summary>
/// The first (deliberately tiny) application use case. It decides what "healthy" means
/// and depends only on a port. The API maps the result to HTTP; it does not decide.
/// </summary>
public sealed class SystemHealthChecker(IDatabaseProbe databaseProbe)
{
    public async Task<HealthReport> CheckAsync(CancellationToken cancellationToken)
    {
        bool databaseAvailable;
        try
        {
            databaseAvailable = await databaseProbe.IsAvailableAsync(cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A probe that throws means "cannot reach it", which is the answer we report.
            databaseAvailable = false;
        }

        return new HealthReport(
            databaseAvailable ? HealthStatus.Healthy : HealthStatus.Unhealthy,
            databaseAvailable);
    }
}
