using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ordering.Infrastructure.Persistence.SqliteSpecific;

/// <summary>
/// PROVIDER-SPECIFIC (SQLite). By convention, EVERYTHING that exists only because the
/// database is SQLite lives in this namespace: choosing the provider, connection strings,
/// and later the decimal value converter and the app-managed concurrency token
/// (see ADR-0001 and ADR-0002). An architecture test fails if SQLite types are used
/// anywhere else in the solution.
/// To move to PostgreSQL: replace this namespace, nothing else changes.
/// </summary>
internal static class SqliteProviderSetup
{
    public static IServiceCollection AddSqliteProvider(this IServiceCollection services, string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);

        // The options callback runs only when a DbContext is first created. Doing the folder work here
        // (not at registration time) means a test host that swaps the database never touches the disk.
        return services.AddDbContext<OrderingDbContext>(options =>
        {
            // SQLite will create the file but not its folder.
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            options.UseSqlite($"Data Source={fullPath}");
        });
    }
}
