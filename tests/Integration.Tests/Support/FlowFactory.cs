using Inventory.Domain.Reservations.Events;
using Inventory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Persistence;
using Shared.Messaging;
using InventoryApp = Inventory.Application;
using OrderingApp = Ordering.Application;

namespace Integration.Tests.Support;

/// <summary>
/// The whole modular monolith in memory: the real composition root (<c>Ordering.Api</c> hosts both contexts), with
/// <list type="bullet">
/// <item><b>one shared open in-memory SQLite connection PER context</b> (two databases, as in production: no shared tables);</item>
/// <item>no background work at all (outbox pollers, bus pump and timeout job are off): the TEST decides when each step runs,
/// with <see cref="DrainAsync"/> and the single-step methods below. No timers, no <c>Task.Delay</c>, no flakiness;</item>
/// <item>one <see cref="TestClock"/> that both contexts read, moved by hand.</item>
/// </list>
/// One factory per test: nothing leaks between tests.
/// </summary>
public sealed class FlowFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _orderingConnection = new("Data Source=:memory:");
    private readonly SqliteConnection _inventoryConnection = new("Data Source=:memory:");

    public FlowFactory()
    {
        _orderingConnection.Open();
        _inventoryConnection.Open();
    }

    public TestClock Clock { get; } = new();

    public InventoryFaults Faults { get; } = new();

    public SqliteConnection InventoryConnection => _inventoryConnection;

    public InMemoryMessageBus Bus => Services.GetRequiredService<InMemoryMessageBus>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Outbox:RunProcessor", "false");
        builder.UseSetting("Inventory:Outbox:RunProcessor", "false");
        builder.UseSetting("Messaging:RunPump", "false");
        builder.UseSetting("Fulfillment:RunTimeoutJob", "false");
        builder.UseSetting("Fulfillment:ReservationTimeout", "00:02:00");
        builder.UseSetting("Inventory:ConcurrencyRetry:MaxAttempts", "3");

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<OrderingDbContext>(services, _orderingConnection);
            ReplaceDbContext<InventoryDbContext>(services, _inventoryConnection);

            // Each context has its OWN IClock port (a different interface); the same fake time feeds both.
            services.RemoveAll<OrderingApp.Abstractions.IClock>();
            services.RemoveAll<InventoryApp.Abstractions.IClock>();
            services.AddSingleton<OrderingApp.Abstractions.IClock>(Clock);
            services.AddSingleton<InventoryApp.Abstractions.IClock>(Clock);

            services.AddSingleton(Faults);
            services.AddScoped<InventoryApp.Messaging.IDomainEventHandler<StockReserved>, FaultInjectingReservedHandler>();
        });
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        // EF registers the options AND an internal configuration object, both generic over the context type.
        foreach (var registration in services
                     .Where(descriptor => descriptor.ServiceType.IsGenericType && descriptor.ServiceType.GenericTypeArguments.Contains(typeof(TContext)))
                     .ToList())
        {
            services.Remove(registration);
        }

        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Database.EnsureCreated();
        return host;
    }

    // ---- single steps: the test is the scheduler ---------------------------------------------------------------------

    /// <summary>Ordering's outbox poller, one tick: puts Ordering's pending messages ON the bus. Returns how many.</summary>
    public Task<int> PublishOrderingOutboxAsync() =>
        Services.GetRequiredService<Ordering.Infrastructure.Persistence.Outbox.OutboxProcessor>().ProcessOnceAsync(CancellationToken.None);

    /// <summary>Inventory's outbox poller, one tick.</summary>
    public Task<int> PublishInventoryOutboxAsync() =>
        Services.GetRequiredService<Inventory.Infrastructure.Persistence.Outbox.OutboxProcessor>().ProcessOnceAsync(CancellationToken.None);

    /// <summary>The bus pump: delivers everything waiting (and retries) to the consumers. Returns the delivery attempts made.</summary>
    public Task<int> DeliverBusAsync() => Bus.DrainAsync();

    /// <summary>The saga's timeout job, one run. Returns how many orders it timed out.</summary>
    public Task<int> RunTimeoutJobAsync() =>
        Services.GetRequiredService<FulfillmentTimeoutService>().RunOnceAsync(CancellationToken.None);

    /// <summary>
    /// Runs every step repeatedly until a full pass finds nothing to do: both outboxes, then the bus. "Eventually consistent"
    /// becomes "consistent once this returns", with no waiting. Throws if the system never settles (an endless message loop).
    /// </summary>
    public async Task DrainAsync()
    {
        for (var pass = 0; pass < 100; pass++)
        {
            var work = await PublishOrderingOutboxAsync() + await PublishInventoryOutboxAsync() + await DeliverBusAsync();
            if (work == 0)
            {
                return;
            }
        }

        throw new InvalidOperationException("The system did not settle after 100 passes: messages are probably looping.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _orderingConnection.Dispose();
            _inventoryConnection.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>One fake time for both contexts, moved by hand.</summary>
public sealed class TestClock : OrderingApp.Abstractions.IClock, InventoryApp.Abstractions.IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>Switches for <see cref="FaultInjectingReservedHandler"/>. Everything is off unless a test turns it on.</summary>
public sealed class InventoryFaults
{
    /// <summary>The next N reservations crash AFTER the stock was reserved in memory and BEFORE anything is committed.</summary>
    public int CrashBeforeCommit { get; set; }

    /// <summary>Runs inside the reservation, after the aggregates were changed and before the commit: a second writer sneaking in.</summary>
    public Func<IServiceScopeFactory, Task>? CompetingWork { get; set; }

    internal bool Running { get; set; }
}

/// <summary>
/// A domain-event handler that exists only in tests. Domain events are dispatched INSIDE the unit of work, after the handler
/// changed the aggregates and before the write (ADR-0010), which is exactly the moment a crash or a race has to be injected to
/// be reproducible. A real system cannot choose that moment; a test can.
/// </summary>
public sealed class FaultInjectingReservedHandler(InventoryFaults faults, IServiceScopeFactory scopes)
    : InventoryApp.Messaging.IDomainEventHandler<StockReserved>
{
    public async Task HandleAsync(StockReserved domainEvent, CancellationToken cancellationToken)
    {
        if (faults.Running)
        {
            return; // the nested "competing" work must not trigger the hook again
        }

        if (faults.CrashBeforeCommit > 0)
        {
            faults.CrashBeforeCommit--;
            throw new InvalidOperationException("simulated crash after reserving, before commit");
        }

        if (faults.CompetingWork is { } work)
        {
            faults.Running = true;
            try
            {
                await work(scopes);
            }
            finally
            {
                faults.Running = false;
            }
        }
    }
}
