using System.Globalization;
using Inventory.Application.Abstractions;
using Inventory.Domain.Reservations;
using Inventory.Domain.Stock;
using Inventory.Infrastructure.Messaging;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Inbox;
using Inventory.Infrastructure.Persistence.Outbox;
using Inventory.Infrastructure.Persistence.Repositories;
using Inventory.Infrastructure.Persistence.SqliteSpecific;
using Inventory.Infrastructure.ReadModel;
using Inventory.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Inventory.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers every Inventory adapter. Reads (all optional): "Inventory:Persistence:DatabasePath",
    /// "Inventory:Outbox:PollingInterval|BatchSize|MaxRetries|RunProcessor". The message BUS is not registered here: it belongs to
    /// the host, Inventory only declares what it subscribes to.
    /// </summary>
    public static IServiceCollection AddInventoryInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var databasePath = configuration[InventoryPersistenceOptions.DatabasePathKey] ?? InventoryPersistenceOptions.DefaultDatabasePath;

        services.AddInventoryPersistence((serviceProvider, options) =>
        {
            var baseDirectory = serviceProvider.GetService<IHostEnvironment>()?.ContentRootPath ?? AppContext.BaseDirectory;
            options.UseInventoryDatabase(databasePath, baseDirectory);
        });

        services.AddSingleton<IClock, SystemClock>();
        services.AddInventoryOutbox(new OutboxProcessorOptions
        {
            PollingInterval = ReadTimeSpan(configuration, "Inventory:Outbox:PollingInterval", TimeSpan.FromSeconds(2)),
            BatchSize = ReadInt(configuration, "Inventory:Outbox:BatchSize", 20),
            MaxRetries = ReadInt(configuration, "Inventory:Outbox:MaxRetries", 5),
            RunProcessor = ReadBool(configuration, "Inventory:Outbox:RunProcessor", true),
        });
        return services;
    }

    /// <summary>The DbContext, repositories, unit of work, inbox, read side and outbox WRITER, with the provider supplied by the caller.</summary>
    public static IServiceCollection AddInventoryPersistence(
        this IServiceCollection services,
        Action<IServiceProvider, DbContextOptionsBuilder> configureProvider)
    {
        ArgumentNullException.ThrowIfNull(configureProvider);

        services.AddDbContext<InventoryDbContext>(configureProvider);

        services.AddScoped<IStockItemRepository, StockItemRepository>();
        services.AddScoped<IStockReservationRepository, StockReservationRepository>();
        services.AddScoped<EfInbox>();
        services.AddScoped<IInbox>(provider => provider.GetRequiredService<EfInbox>());
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IStockReadRepository, StockReadRepository>();

        services.AddSingleton(OutboxTypeRegistry.CreateDefault());
        services.AddScoped<IIntegrationEventPublisher, OutboxIntegrationEventPublisher>();

        InventoryMessageSubscriptions.Register(services);
        return services;
    }

    /// <summary>The outbox DELIVERY side: Inventory's own poller, handing its own table's rows to the shared bus.</summary>
    public static IServiceCollection AddInventoryOutbox(this IServiceCollection services, OutboxProcessorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        services.AddSingleton(options);
        services.AddSingleton<OutboxProcessor>();
        if (options.RunProcessor)
        {
            services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<OutboxProcessor>());
        }

        return services;
    }

    /// <summary>EnsureCreated for Inventory's database. Development convenience only (see docs/05-infrastructure/sqlite-vs-production-database.md).</summary>
    public static async Task InitializeInventoryDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Database.EnsureCreatedAsync(cancellationToken);
    }

    private static bool ReadBool(IConfiguration configuration, string key, bool fallback) =>
        bool.TryParse(configuration[key], out var value) ? value : fallback;

    private static int ReadInt(IConfiguration configuration, string key, int fallback) =>
        int.TryParse(configuration[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static TimeSpan ReadTimeSpan(IConfiguration configuration, string key, TimeSpan fallback) =>
        TimeSpan.TryParse(configuration[key], CultureInfo.InvariantCulture, out var value) ? value : fallback;
}
