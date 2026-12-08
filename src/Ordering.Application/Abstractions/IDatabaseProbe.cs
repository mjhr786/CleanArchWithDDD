namespace Ordering.Application.Abstractions;

/// <summary>
/// A PORT: what the Application layer needs from the outside world, expressed in the
/// Application's own words. Infrastructure provides the implementation (an ADAPTER).
/// This is the dependency rule in one interface: Application defines it, Infrastructure
/// depends on it, never the other way round.
/// </summary>
public interface IDatabaseProbe
{
    /// <summary>True if the database can be reached right now.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
}
