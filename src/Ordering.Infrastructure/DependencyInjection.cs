using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.SqliteSpecific;

namespace Ordering.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers every Infrastructure adapter. Called once, by the composition root.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string databasePath)
    {
        services.AddSqliteProvider(databasePath);
        services.AddScoped<IDatabaseProbe, DatabaseProbe>();
        return services;
    }

    /// <summary>
    /// Creates the database if it does not exist. Teaching shortcut: a real system applies
    /// reviewed EF Core migrations from the deployment pipeline instead (see ADR-0001,
    /// "What would change in production").
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
    }
}
