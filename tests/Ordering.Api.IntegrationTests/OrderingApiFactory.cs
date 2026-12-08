using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Ordering.Application.Abstractions;
using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.Outbox;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// Hosts the real API in memory (docs/06-presentation/request-lifecycle.md is the path every test request takes).
/// <list type="bullet">
/// <item>The database is SQLite IN MEMORY on ONE shared, open connection owned by this factory (ADR-0001): the database lives
/// exactly as long as the factory. No file, no Docker.</item>
/// <item>The environment is "Testing", not Development: the startup EnsureCreated/seed step does not run, the factory creates
/// the schema itself, and error responses behave like production (no exception details).</item>
/// <item>The outbox poller is NOT started (<c>Outbox:RunProcessor=false</c>); tests call <see cref="OutboxProcessor"/> explicitly.</item>
/// <item>The clock is a <see cref="TestClock"/> the test moves by hand.</item>
/// </list>
/// </summary>
public sealed class OrderingApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public OrderingApiFactory()
    {
        _connection.Open();
    }

    public TestClock Clock { get; } = new();

    public FaultInjection Faults { get; } = new();

    public SqliteConnection Connection => _connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Outbox:RunProcessor", "false");

        builder.ConfigureServices(services =>
        {
            // Replace the file database registered by the real composition root. EF Core registers the options AND a separate
            // (internal) configuration object, both generic over the context type; matching the generic argument removes both.
            var efRegistrations = services
                .Where(descriptor => descriptor.ServiceType.IsGenericType
                    && descriptor.ServiceType.GenericTypeArguments.Contains(typeof(OrderingDbContext)))
                .ToList();
            foreach (var registration in efRegistrations)
            {
                services.Remove(registration);
            }

            services.AddDbContext<OrderingDbContext>(options => options.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);

            // Test-only domain event handler that misbehaves on demand (see FaultInjection).
            services.AddSingleton(Faults);
            services.AddSingleton(this);
            services.AddScoped<IDomainEventHandler<OrderSubmitted>, FaultInjectingSubmittedHandler>();
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>Runs the outbox poller once, like the background service would on one tick.</summary>
    public async Task<int> ProcessOutboxAsync()
    {
        var processor = Services.GetRequiredService<OutboxProcessor>();
        return await processor.ProcessOnceAsync(CancellationToken.None);
    }

    /// <summary>Opens a fresh DbContext on the shared connection, for assertions and for seeding rows.</summary>
    public async Task<T> WithDbContextAsync<T>(Func<OrderingDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<OrderingDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>A clock the test moves by hand.</summary>
public sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}
