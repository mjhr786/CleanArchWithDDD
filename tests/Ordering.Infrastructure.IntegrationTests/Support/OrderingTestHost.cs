using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ordering.Api.Composition;
using Ordering.Application.Abstractions;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.Outbox;
using Shared.Messaging;

namespace Ordering.Infrastructure.IntegrationTests.Support;

/// <summary>
/// A reusable fixture: the real Infrastructure and the real Application wiring, on SQLite IN MEMORY.
/// An in-memory SQLite database exists only while its connection stays open, so this class opens ONE connection, keeps it for
/// the life of the test, and hands the same connection to every DbContext (CLAUDE.md: "shared open connection").
/// Create one per test; no state leaks between tests. Nothing external is needed: no Docker, no server.
/// </summary>
public sealed class OrderingTestHost : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private OrderingTestHost(SqliteConnection connection, ServiceProvider services, TestClock clock)
    {
        _connection = connection;
        Services = services;
        Clock = clock;
    }

    public ServiceProvider Services { get; }

    public TestClock Clock { get; }

    public InMemoryMessageBus Bus => Services.GetRequiredService<InMemoryMessageBus>();

    public OutboxProcessor Processor => Services.GetRequiredService<OutboxProcessor>();

    /// <param name="configureServices">Lets a test add or replace services, for example an event handler that throws.</param>
    /// <param name="outbox">Poller settings (the hosted service itself is never started here; tests call ProcessOnceAsync).</param>
    public static async Task<OrderingTestHost> CreateAsync(Action<IServiceCollection>? configureServices = null, OutboxProcessorOptions? outbox = null)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var clock = new TestClock();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.None));
        services.AddSingleton<IClock>(clock);
        services.AddSingleton<IOrderLimitsProvider>(new OrderLimitsProvider(10_000m));

        // The real adapters; only the database provider differs from production (one shared in-memory connection).
        services.AddOrderingPersistence((_, options) => options.UseSqlite(connection));
        services.AddSingleton<InMemoryMessageBus>();
        services.AddSingleton<IIntegrationEventBus>(provider => provider.GetRequiredService<InMemoryMessageBus>());
        services.AddOrderingOutbox(outbox ?? new OutboxProcessorOptions { MaxRetries = 3 });
        services.AddOrderingCatalogAdapter();
        services.AddOrderingFulfillment(new Ordering.Application.Fulfillment.FulfillmentOptions(), new FulfillmentTimeoutOptions { RunJob = false });
        services.AddApplication();
        configureServices?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database.EnsureCreatedAsync();
        }

        return new OrderingTestHost(connection, provider, clock);
    }

    /// <summary>A fresh scope = a fresh DbContext with an EMPTY change tracker, exactly like a new HTTP request.</summary>
    public AsyncServiceScope NewScope() => Services.CreateAsyncScope();

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

/// <summary>A clock the test moves by hand, so ordering by "created at" is deterministic.</summary>
public sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}
