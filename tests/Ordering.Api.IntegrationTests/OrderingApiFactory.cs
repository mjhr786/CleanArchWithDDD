using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// Hosts the real API in memory. The database is SQLite IN MEMORY on ONE shared, open connection
/// (ADR-0001): an in-memory SQLite database vanishes when its connection closes, so this factory
/// owns the connection for the whole life of the test host and every DbContext reuses it.
/// No file is written and no external service is needed.
/// </summary>
public sealed class OrderingApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public OrderingApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Replace the file database registered by the real composition root.
            // EF Core 9+ registers the options AND a separate (internal) configuration object, both generic
            // over the context type. Matching on the generic argument removes both without touching EF internals.
            var efRegistrations = services
                .Where(descriptor => descriptor.ServiceType.IsGenericType
                    && descriptor.ServiceType.GenericTypeArguments.Contains(typeof(OrderingDbContext)))
                .ToList();
            foreach (var registration in efRegistrations)
            {
                services.Remove(registration);
            }

            services.AddDbContext<OrderingDbContext>(options => options.UseSqlite(_connection));
        });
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
