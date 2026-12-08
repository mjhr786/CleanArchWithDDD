namespace Ordering.Infrastructure;

/// <summary>
/// Provider-neutral names of the persistence settings. Note "DatabasePath", not "SqlitePath": swapping the provider later
/// should not rename configuration. Relative paths are resolved against the application's content root, not the current directory.
/// </summary>
public static class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public const string DatabasePathKey = "Persistence:DatabasePath";

    /// <summary>A file under the app's "data" folder.</summary>
    public const string DefaultDatabasePath = "data/ordering.db";

    /// <summary>Opt-in switch for creating the database at startup. The composition root additionally requires the Development environment.</summary>
    public const string ApplyOnStartupKey = "Persistence:ApplyOnStartup";

    /// <summary>Development only: also insert the demo customer ("Persistence:SeedDemoData").</summary>
    public const string SeedDemoDataKey = "Persistence:SeedDemoData";
}
