using System.Reflection;
using Ordering.Domain.Abstractions;
using Ordering.Infrastructure;

namespace Ordering.Architecture.Tests.Support;

/// <summary>The four production assemblies, plus the namespaces they must live in.</summary>
internal static class ProductionAssemblies
{
    public static readonly Assembly Domain = typeof(IDomainEvent).Assembly;
    public static readonly Assembly Application = typeof(Ordering.Application.Messaging.ICommandDispatcher).Assembly;
    public static readonly Assembly Infrastructure = typeof(PersistenceOptions).Assembly;
    public static readonly Assembly Api = typeof(Program).Assembly;

    public static readonly Assembly InventoryDomain = typeof(Inventory.Domain.Stock.StockItem).Assembly;
    public static readonly Assembly InventoryApplication = typeof(Inventory.Application.Messaging.CommandDispatcher).Assembly;
    public static readonly Assembly InventoryInfrastructure = typeof(Inventory.Infrastructure.InventoryPersistenceOptions).Assembly;
    public static readonly Assembly Contracts = typeof(Shared.Contracts.IntegrationEvent).Assembly;
    public static readonly Assembly Messaging = typeof(Shared.Messaging.IIntegrationEventBus).Assembly;

    public const string InventorySqliteSpecificNamespace = "Inventory.Infrastructure.Persistence.SqliteSpecific";

    public const string DomainNamespace = "Ordering.Domain";
    public const string ApplicationNamespace = "Ordering.Application";
    public const string InfrastructureNamespace = "Ordering.Infrastructure";
    public const string ApiNamespace = "Ordering.Api";

    /// <summary>
    /// Convention (ADR-0002): everything that exists only because the database is SQLite lives here.
    /// </summary>
    public const string SqliteSpecificNamespace = "Ordering.Infrastructure.Persistence.SqliteSpecific";
}
