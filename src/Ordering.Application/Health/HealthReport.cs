namespace Ordering.Application.Health;

public enum HealthStatus
{
    Healthy,
    Unhealthy,
}

/// <summary>Result of a health check, independent of HTTP.</summary>
public sealed record HealthReport(HealthStatus Status, bool DatabaseAvailable);
