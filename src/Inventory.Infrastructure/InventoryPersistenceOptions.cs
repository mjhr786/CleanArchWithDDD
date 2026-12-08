namespace Inventory.Infrastructure;

/// <summary>
/// Provider-neutral names of Inventory's settings. Inventory has its OWN database: a different file, a different key, no shared
/// tables (docs/07-integration/multi-database-on-sqlite.md). Relative paths are resolved against the host's content root.
/// </summary>
public static class InventoryPersistenceOptions
{
    public const string DatabasePathKey = "Inventory:Persistence:DatabasePath";

    /// <summary>A file under the app's "data" folder, next to (never inside) Ordering's.</summary>
    public const string DefaultDatabasePath = "data/inventory.db";

    public const string ApplyOnStartupKey = "Inventory:Persistence:ApplyOnStartup";

    /// <summary>Development only: insert demo stock levels ("Inventory:Persistence:SeedDemoData").</summary>
    public const string SeedDemoDataKey = "Inventory:Persistence:SeedDemoData";
}
