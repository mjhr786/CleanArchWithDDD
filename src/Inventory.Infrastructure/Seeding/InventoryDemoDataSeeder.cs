using Inventory.Domain.Stock;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure.Seeding;

/// <summary>
/// Development-only demo stock. The SKUs match the Catalog's demo products used by Ordering, so an order built from
/// src/Ordering.Api/requests/ordering.http finds stock. BOOK-EUR has exactly ONE unit on purpose: the last-unit scenario.
/// </summary>
public static class InventoryDemoDataSeeder
{
    public static readonly IReadOnlyDictionary<string, int> DemoStock = new Dictionary<string, int>
    {
        ["TSHIRT-BLUE-M"] = 50,
        ["MUG-WHITE"] = 5,
        ["BOOK-EUR"] = 1,
    };

    /// <summary>Idempotent: SKUs that already exist are left alone.</summary>
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();

        var existing = (await dbContext.StockItems.Select(item => item.Id).ToListAsync(cancellationToken)).Select(sku => sku.Value).ToHashSet();
        foreach (var (sku, onHand) in DemoStock.Where(entry => !existing.Contains(entry.Key)))
        {
            dbContext.StockItems.Add(StockItem.Create(Sku.Create(sku).Value, onHand).Value);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
