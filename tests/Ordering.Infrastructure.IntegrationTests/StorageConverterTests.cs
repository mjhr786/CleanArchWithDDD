using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.IntegrationTests.Support;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.Outbox;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// Why the SQLite storage conversions exist (docs/05-infrastructure/sqlite-vs-production-database.md). The first test shows the
/// problem the converter solves; the others show the solution working.
/// </summary>
public class StorageConverterTests
{
    [Fact]
    public async Task Without_the_converter_SQLite_would_sort_decimals_as_text_so_9_comes_after_10()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var scope = host.NewScope();
        var database = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database;

        var sortedAsText = await database
            .SqlQueryRaw<string>("SELECT Value FROM (SELECT '9.00' AS Value UNION ALL SELECT '10.00') ORDER BY Value")
            .ToListAsync();

        sortedAsText.Should().Equal("10.00", "9.00");
    }

    [Fact]
    public async Task With_the_converter_money_sorts_and_sums_correctly_in_the_database()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Order.StartDraft(OrderId.New(), Ordering.Domain.Customers.CustomerId.New(), host.Clock.UtcNow);
        order.AddLine(ProductId.New(), Ordering.Domain.Shared.Sku.Create("CHEAP-1").Value, "Cheap", Samples.Usd(9m), Samples.Qty(1), Samples.Limits, host.Clock.UtcNow);
        order.AddLine(ProductId.New(), Ordering.Domain.Shared.Sku.Create("DEAR-1").Value, "Dear", Samples.Usd(10m), Samples.Qty(1), Samples.Limits, host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var scope = host.NewScope();
        var database = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database;

        (await database.SqlQueryRaw<long>("SELECT UnitPriceAmount AS Value FROM OrderLines ORDER BY UnitPriceAmount DESC").ToListAsync()).Should().Equal(1000L, 900L);
        (await database.SqlQueryRaw<long>("SELECT SUM(UnitPriceAmount) AS Value FROM OrderLines").SingleAsync()).Should().Be(1900L);
    }

    [Fact]
    public async Task Timestamps_round_trip_exactly_and_sort_chronologically()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using (var scope = host.NewScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var early = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(5)).AddTicks(7); // 2025-12-31 19:00 UTC, with a sub-millisecond tick
            var late = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);                     // 2026-01-01 00:00 UTC: later as an instant, although its clock reading looks "equal"
            dbContext.OutboxMessages.Add(new OutboxMessage { Id = Guid.NewGuid(), OccurredOn = late, Type = "T", Payload = "{}" });
            dbContext.OutboxMessages.Add(new OutboxMessage { Id = Guid.NewGuid(), OccurredOn = early, Type = "T", Payload = "{}" });
            await dbContext.SaveChangesAsync();
        }

        await using var verify = host.NewScope();
        var rows = await verify.ServiceProvider.GetRequiredService<OrderingDbContext>().OutboxMessages
            .AsNoTracking().OrderBy(message => message.OccurredOn).ToListAsync();

        rows[0].OccurredOn.Should().Be(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(5)).AddTicks(7), "the instant is preserved exactly");
        rows[0].OccurredOn.Offset.Should().Be(TimeSpan.Zero, "we store instants, so the offset comes back as UTC");
        rows[1].OccurredOn.Should().BeAfter(rows[0].OccurredOn);
    }

    [Fact]
    public async Task A_decimal_with_more_than_two_places_is_refused_instead_of_silently_truncated()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var scope = host.NewScope();
        var model = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Model;

        // Money rounds to 2 places, so the Domain can never produce this; the converter is the second line of defence.
        var converter = model.GetEntityTypes().Single(type => type.ClrType == typeof(Ordering.Domain.Shared.Money))
            .FindProperty(nameof(Ordering.Domain.Shared.Money.Amount))!.GetValueConverter()!;

        converter.ConvertToProvider(19.99m).Should().Be(1999L);
        var act = () => converter.ConvertToProvider(1.234m);
        act.Should().Throw<InvalidOperationException>().WithMessage("*more than 2 decimal places*");
    }
}
