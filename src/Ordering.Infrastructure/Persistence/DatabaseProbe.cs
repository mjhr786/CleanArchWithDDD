using Ordering.Application.Abstractions;

namespace Ordering.Infrastructure.Persistence;

/// <summary>Adapter for the <see cref="IDatabaseProbe"/> port.</summary>
internal sealed class DatabaseProbe(OrderingDbContext dbContext) : IDatabaseProbe
{
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        dbContext.Database.CanConnectAsync(cancellationToken);
}
