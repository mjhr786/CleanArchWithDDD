namespace Ordering.Architecture.Tests.Support;

/// <summary>Namespaces a layer must never depend on. NetArchTest matches by namespace prefix.</summary>
internal static class ForbiddenDependencies
{
    public const string EfCore = "Microsoft.EntityFrameworkCore";
    public const string AspNetCore = "Microsoft.AspNetCore";

    /// <summary>Namespaces of the SQLite driver. (EF's UseSqlite lives elsewhere: see ProviderUsageScanner.)</summary>
    public static readonly string[] SqliteDriver = ["Microsoft.Data.Sqlite", "SQLitePCL"];

    /// <summary>Everything Domain must not know about.</summary>
    public static readonly string[] ForDomain =
    [
        ProductionAssemblies.ApplicationNamespace,
        ProductionAssemblies.InfrastructureNamespace,
        ProductionAssemblies.ApiNamespace,
        EfCore,
        AspNetCore,
        .. SqliteDriver,
    ];

    /// <summary>Everything Application must not know about.</summary>
    public static readonly string[] ForApplication =
    [
        ProductionAssemblies.InfrastructureNamespace,
        ProductionAssemblies.ApiNamespace,
        EfCore,
        AspNetCore,
        .. SqliteDriver,
    ];

    /// <summary>Infrastructure implements Application's ports; it must not know about the Api that hosts it.</summary>
    public static readonly string[] ForInfrastructure =
    [
        ProductionAssemblies.ApiNamespace,
        AspNetCore,
    ];

    /// <summary>The composition root wires things; it must not talk to the database directly.</summary>
    public static readonly string[] ForApi =
    [
        EfCore,
        "Ordering.Infrastructure.Persistence",
        .. SqliteDriver,
    ];
}
