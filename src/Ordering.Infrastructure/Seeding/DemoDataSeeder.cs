using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Customers;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Infrastructure.Seeding;

/// <summary>
/// Development-only demo data: one customer. The demo CATALOG items are not rows: the fake catalog
/// (<see cref="AntiCorruption.InMemoryCatalogHttpClient.DemoProducts"/>) already knows three products with fixed ids.
/// The ids below are what src/Ordering.Api/requests/ordering.http uses.
/// </summary>
public static class DemoDataSeeder
{
    public static readonly Guid DemoCustomerId = new("aaaaaaaa-0000-0000-0000-000000000001");

    /// <summary>Idempotent: running it twice does not create a second customer.</summary>
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var id = new CustomerId(DemoCustomerId);

        if (await dbContext.Customers.AnyAsync(customer => customer.Id == id, cancellationToken))
        {
            return;
        }

        var customer = Customer.Register(id, "Demo Customer").Value;
        dbContext.Customers.Add(customer);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
