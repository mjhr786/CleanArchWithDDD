using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Persistence.Fulfillment;
using Ordering.Infrastructure.Persistence.Inbox;
using Shared.Messaging;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.AntiCorruption;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Ordering.Infrastructure.Health;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.Idempotency;
using Ordering.Infrastructure.Persistence.Outbox;
using Ordering.Infrastructure.Persistence.Repositories;
using Ordering.Infrastructure.Persistence.SqliteSpecific;
using Ordering.Infrastructure.ReadModel;
using Ordering.Infrastructure.Time;

namespace Ordering.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers every Infrastructure adapter. Called once, by the composition root. Reads (all optional, with defaults):
    /// "Persistence:DatabasePath", "Outbox:PollingInterval|BatchSize|MaxRetries", "Ordering:MaxOrderTotal".
    /// Configuration is read by hand (no binder package): the settings are few and the code stays obvious.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var databasePath = configuration[PersistenceOptions.DatabasePathKey] ?? PersistenceOptions.DefaultDatabasePath;

        // Registered before AddOrderingPersistence, whose TryAdd default then steps aside.
        services.AddSingleton(new IdempotencyOptions
        {
            InProgressTimeout = ReadTimeSpan(configuration, "Idempotency:InProgressTimeout", TimeSpan.FromSeconds(60)),
        });

        // PROVIDER CHOICE happens in exactly one line. The relative path is based on the host's content root.
        services.AddOrderingPersistence((serviceProvider, options) =>
        {
            var baseDirectory = serviceProvider.GetService<IHostEnvironment>()?.ContentRootPath ?? AppContext.BaseDirectory;
            options.UseOrderingDatabase(databasePath, baseDirectory);
        });

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IOrderLimitsProvider>(new OrderLimitsProvider(
            ReadDecimal(configuration, "Ordering:MaxOrderTotal", OrderLimitsProvider.DefaultMaxOrderTotal)));

        services.AddOrderingOutbox(new OutboxProcessorOptions
        {
            PollingInterval = ReadTimeSpan(configuration, "Outbox:PollingInterval", TimeSpan.FromSeconds(2)),
            BatchSize = ReadInt(configuration, "Outbox:BatchSize", 20),
            MaxRetries = ReadInt(configuration, "Outbox:MaxRetries", 5),
            RunProcessor = ReadBool(configuration, "Outbox:RunProcessor", true),
        });

        services.AddOrderingCatalogAdapter();

        services.AddOrderingFulfillment(
            new FulfillmentOptions
            {
                ReservationTimeout = ReadTimeSpan(configuration, "Fulfillment:ReservationTimeout", TimeSpan.FromMinutes(2)),
                TimeoutBatchSize = ReadInt(configuration, "Fulfillment:TimeoutBatchSize", 50),
            },
            new FulfillmentTimeoutOptions
            {
                CheckInterval = ReadTimeSpan(configuration, "Fulfillment:CheckInterval", TimeSpan.FromSeconds(30)),
                RunJob = ReadBool(configuration, "Fulfillment:RunTimeoutJob", true),
            });

        services.AddSingleton(new OutboxHealthOptions
        {
            DegradedAfter = ReadTimeSpan(configuration, "Outbox:DegradedAfter", TimeSpan.FromMinutes(1)),
            UnhealthyAfter = ReadTimeSpan(configuration, "Outbox:UnhealthyAfter", TimeSpan.FromMinutes(10)),
        });
        return services;
    }

    /// <summary>
    /// Adds the readiness checks (database reachable, outbox lag). Called from the Api's AddApi(): the Api decides WHERE
    /// health is exposed, Infrastructure knows WHAT can be unhealthy. Both carry the "ready" tag; liveness has no checks.
    /// </summary>
    public static IHealthChecksBuilder AddOrderingHealthChecks(this IHealthChecksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag])
            .AddCheck<OutboxLagHealthCheck>("outbox-lag", tags: [ReadyTag]);
    }

    public const string ReadyTag = "ready";

    /// <summary>
    /// The DbContext, repositories, unit of work, read side and outbox WRITER, with the database provider supplied by the
    /// caller. Production passes SQLite from <see cref="AddInfrastructure"/>; the integration tests pass SQLite on one
    /// shared in-memory connection. The poller is separate (<see cref="AddOrderingOutbox"/>).
    /// </summary>
    public static IServiceCollection AddOrderingPersistence(
        this IServiceCollection services,
        Action<IServiceProvider, DbContextOptionsBuilder> configureProvider)
    {
        ArgumentNullException.ThrowIfNull(configureProvider);

        services.AddDbContext<OrderingDbContext>(configureProvider);

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<EfInbox>();
        services.AddScoped<IInbox>(provider => provider.GetRequiredService<EfInbox>());
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IOrderFulfillmentStates, OrderFulfillmentStateRepository>();
        services.AddScoped<IOrderReadRepository, OrderReadRepository>();
        services.AddScoped<IDatabaseProbe, DatabaseProbe>();
        services.TryAddSingleton(new IdempotencyOptions());
        services.AddScoped<IIdempotencyStore, EfIdempotencyStore>();

        services.AddSingleton(OutboxTypeRegistry.CreateDefault());
        services.AddScoped<IIntegrationEventPublisher, OutboxIntegrationEventPublisher>();
        return services;
    }

    /// <summary>
    /// The saga's settings, its timeout job, and Ordering's subscriptions to the bus. The bus ITSELF
    /// (<see cref="IIntegrationEventBus"/>) is registered by the composition root: Ordering only says what it listens to.
    /// </summary>
    public static IServiceCollection AddOrderingFulfillment(
        this IServiceCollection services,
        FulfillmentOptions options,
        FulfillmentTimeoutOptions timeoutOptions)
    {
        services.AddSingleton(options);
        services.AddSingleton(timeoutOptions);
        services.AddSingleton<FulfillmentTimeoutService>();
        if (timeoutOptions.RunJob)
        {
            services.AddHostedService(provider => provider.GetRequiredService<FulfillmentTimeoutService>());
        }

        OrderingMessageSubscriptions.Register(services);
        return services;
    }

    /// <summary>The outbox DELIVERY side: the single-instance poller that hands rows to the shared bus.</summary>
    public static IServiceCollection AddOrderingOutbox(this IServiceCollection services, OutboxProcessorOptions options)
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

    /// <summary>The Catalog adapter and its anti-corruption layer, backed by the in-memory fake Catalog.</summary>
    public static IServiceCollection AddOrderingCatalogAdapter(this IServiceCollection services)
    {
        services.AddSingleton<ICatalogHttpClient>(_ => InMemoryCatalogHttpClient.WithDemoProducts());
        services.AddSingleton<CatalogTranslator>();
        services.AddScoped<ICatalogPriceProvider, CatalogPriceProvider>();
        return services;
    }

    /// <summary>
    /// Creates the database schema if it does not exist (EnsureCreated). A DEVELOPMENT convenience only: it cannot evolve an
    /// existing schema. The composition root calls it only in the Development environment and only when
    /// "Persistence:ApplyOnStartup" is true. A real system applies reviewed EF Core migrations from the deployment pipeline
    /// instead (docs/05-infrastructure/sqlite-vs-production-database.md, "Migrations").
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
    }

    private static bool ReadBool(IConfiguration configuration, string key, bool fallback) =>
        bool.TryParse(configuration[key], out var value) ? value : fallback;

    private static int ReadInt(IConfiguration configuration, string key, int fallback) =>
        int.TryParse(configuration[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static decimal ReadDecimal(IConfiguration configuration, string key, decimal fallback) =>
        decimal.TryParse(configuration[key], NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static TimeSpan ReadTimeSpan(IConfiguration configuration, string key, TimeSpan fallback) =>
        TimeSpan.TryParse(configuration[key], CultureInfo.InvariantCulture, out var value) ? value : fallback;
}
