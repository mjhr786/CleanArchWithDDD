using Microsoft.EntityFrameworkCore;

namespace Ordering.Infrastructure.Persistence.SqliteSpecific;

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// By convention, EVERYTHING that exists only because the database is SQLite lives in this namespace: choosing the
/// provider and the connection string, the decimal and date storage rules (<see cref="SqliteModelConventions"/>) and the
/// application-managed concurrency token (<see cref="SqliteVersionTokens"/>). An architecture test fails if SQLite
/// types are used anywhere else in the solution. To move to PostgreSQL: replace this namespace, nothing else changes.
/// </summary>
internal static class SqliteProviderSetup
{
    /// <summary>Resolves the file path (relative paths are based on <paramref name="baseDirectory"/>), makes sure its folder exists, and selects SQLite.</summary>
    public static void UseOrderingDatabase(this DbContextOptionsBuilder options, string databasePath, string baseDirectory)
    {
        var fullPath = Path.GetFullPath(databasePath, baseDirectory);

        // SQLite will create the file but not its folder.
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        options.UseSqlite($"Data Source={fullPath}");
    }
}
