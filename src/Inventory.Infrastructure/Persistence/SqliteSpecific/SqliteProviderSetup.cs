using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.SqliteSpecific;

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// Chooses SQLite and builds the connection string for INVENTORY'S database file. Everything that exists only because the
/// provider is SQLite lives in this namespace (an architecture test enforces it, for each context separately).
/// </summary>
internal static class SqliteProviderSetup
{
    public static void UseInventoryDatabase(this DbContextOptionsBuilder options, string databasePath, string baseDirectory)
    {
        var fullPath = Path.GetFullPath(databasePath, baseDirectory);

        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        options.UseSqlite($"Data Source={fullPath}");
    }
}
