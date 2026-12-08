namespace Ordering.Infrastructure;

/// <summary>
/// Provider-neutral persistence settings. The Api binds these from appsettings.json
/// ("Persistence" section). Note the name: "DatabasePath", not "SqlitePath". Swapping
/// the provider later should not rename configuration.
/// </summary>
public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    /// <summary>
    /// Path of the database file. Relative paths are resolved against the application's
    /// content root by the composition root, not against the current directory.
    /// </summary>
    public string DatabasePath { get; init; } = "data/ordering.db";
}
