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

    /// <summary>
    /// What an ENDPOINT class (one feature file in Ordering.Api.Endpoints) must not touch: the database, the repositories and
    /// ports (Domain aggregates/value objects, Application.Abstractions) and Infrastructure. It may use the dispatchers, the
    /// commands and queries, its own contracts, and <c>Domain.Results</c> (the Result type the dispatcher returns).
    /// </summary>
    public static readonly string[] ForEndpoints =
    [
        EfCore,
        ProductionAssemblies.InfrastructureNamespace,
        "Ordering.Domain.Orders",
        "Ordering.Domain.Customers",
        "Ordering.Domain.Shared",
        "Ordering.Domain.Abstractions",
        "Ordering.Application.Abstractions",
        .. SqliteDriver,
    ];

    /// <summary>Inventory's Domain: nothing outside itself, and in particular neither Ordering nor the messaging/contract projects.</summary>
    public static readonly string[] ForInventoryDomain =
    [
        "Inventory.Application",
        "Inventory.Infrastructure",
        "Ordering",
        "Shared",
        EfCore,
        AspNetCore,
        .. SqliteDriver,
    ];

    public static readonly string[] ForInventoryApplication =
    [
        "Inventory.Infrastructure",
        "Ordering",
        EfCore,
        AspNetCore,
        .. SqliteDriver,
    ];

    public static readonly string[] ForInventoryInfrastructure =
    [
        "Ordering",
        AspNetCore,
    ];
}
