using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using Ordering.Infrastructure.IntegrationTests.Support;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// The persistence-ignorant Domain survives a trip through the database: whatever goes in comes back, including value
/// objects and strongly typed ids. Reloading happens in a NEW scope (a new DbContext with an empty change tracker), so the
/// result comes from the database, not from EF's identity map.
/// </summary>
public class PersistenceRoundTripTests
{
    [Fact]
    public async Task An_order_with_lines_and_an_address_comes_back_with_identical_state()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var original = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(original);

        await using var scope = host.NewScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(original.Id, CancellationToken.None);

        loaded.Should().NotBeNull();
        loaded.Should().NotBeSameAs(original);
        loaded!.Id.Should().Be(original.Id);
        loaded.CustomerId.Should().Be(original.CustomerId);
        loaded.Status.Should().Be(OrderStatus.Draft);
        loaded.ShippingAddress.Should().Be(original.ShippingAddress);
        loaded.CancellationReason.Should().BeNull();
        loaded.Currency.Should().Be(Currency.Usd);
        loaded.Total.Should().Be(original.Total);
        loaded.Total!.Amount.Should().Be(48.48m);

        loaded.Lines.Should().HaveCount(2);
        foreach (var expected in original.Lines)
        {
            var actual = loaded.Lines.Single(line => line.Id == expected.Id);
            actual.ProductId.Should().Be(expected.ProductId);
            actual.Sku.Should().Be(expected.Sku);
            actual.ProductName.Should().Be(expected.ProductName);
            actual.UnitPrice.Should().Be(expected.UnitPrice);
            actual.Quantity.Should().Be(expected.Quantity);
            actual.LineTotal.Should().Be(expected.LineTotal);
        }
    }

    [Fact]
    public async Task A_loaded_order_keeps_enforcing_its_rules_because_the_real_domain_object_is_rebuilt()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var original = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(original);

        await using var scope = host.NewScope();
        var loaded = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(original.Id, CancellationToken.None))!;

        // INV-ORD-05 in action on a reloaded aggregate: submitting works, and afterwards the order is no longer editable.
        loaded.Submit(Samples.Limits, host.Clock.UtcNow).IsSuccess.Should().BeTrue();
        loaded.AddLine(ProductId.New(), Sku.Create("EXTRA-1").Value, "Extra", Samples.Usd(1m), Samples.Qty(1), Samples.Limits, host.Clock.UtcNow)
            .Error.Should().Be(OrderErrors.OrderNotEditable);
    }

    [Fact]
    public async Task A_cancelled_order_round_trips_its_status_and_reason()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        order.Cancel("Changed my mind", host.Clock.UtcNow).IsSuccess.Should().BeTrue();
        await host.SaveAsync(order);

        await using var scope = host.NewScope();
        var loaded = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))!;

        loaded.Status.Should().Be(OrderStatus.Cancelled);
        loaded.CancellationReason!.Text.Should().Be("Changed my mind");
    }

    [Fact]
    public async Task Changes_to_the_lines_are_saved_and_removed_lines_are_deleted()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);
        var lineToRemove = order.Lines.First().Id;
        var lineToChange = order.Lines.Last().Id;

        await using (var scope = host.NewScope())
        {
            var loaded = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))!;
            loaded.RemoveLine(lineToRemove, host.Clock.UtcNow).IsSuccess.Should().BeTrue();
            loaded.ChangeLineQuantity(lineToChange, Samples.Qty(5), Samples.Limits, host.Clock.UtcNow).IsSuccess.Should().BeTrue();
            (await scope.ServiceProvider.GetRequiredService<Ordering.Application.Abstractions.IUnitOfWork>().CommitAsync(CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        await using var verify = host.NewScope();
        var reloaded = (await verify.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))!;
        reloaded.Lines.Should().ContainSingle().Which.Quantity.Value.Should().Be(5);
        (await verify.ServiceProvider.GetRequiredService<OrderingDbContext>().Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM OrderLines").SingleAsync()).Should().Be(1, "the removed line must be gone from the table");
    }

    [Fact]
    public async Task A_line_added_to_an_already_saved_order_is_inserted_not_updated()
    {
        // The classic mapping bug: the domain assigns the new line's Guid id, so without ValueGeneratedNever() EF assumes a line
        // with a non-empty key already exists and issues an UPDATE (which touches 0 rows and fails).
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using (var scope = host.NewScope())
        {
            var loaded = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))!;
            loaded.AddLine(ProductId.New(), Sku.Create("STICKER-1").Value, "Sticker", Samples.Usd(2m), Samples.Qty(3), Samples.Limits, host.Clock.UtcNow)
                .IsSuccess.Should().BeTrue();
            (await scope.ServiceProvider.GetRequiredService<Ordering.Application.Abstractions.IUnitOfWork>().CommitAsync(CancellationToken.None))
                .IsSuccess.Should().BeTrue();
        }

        await using var verify = host.NewScope();
        var reloaded = (await verify.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))!;
        reloaded.Lines.Should().HaveCount(3);
        reloaded.Lines.Should().Contain(line => line.Sku.Value == "STICKER-1" && line.Quantity.Value == 3);
    }

    [Fact]
    public async Task A_customer_round_trips()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var customer = Customer.Register(CustomerId.New(), "Ada Lovelace").Value;
        customer.ChangeTier(LoyaltyTier.Gold);

        await using (var scope = host.NewScope())
        {
            scope.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(customer);
            (await scope.ServiceProvider.GetRequiredService<Ordering.Application.Abstractions.IUnitOfWork>().CommitAsync(CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        await using var verify = host.NewScope();
        var loaded = (await verify.ServiceProvider.GetRequiredService<ICustomerRepository>().GetByIdAsync(customer.Id, CancellationToken.None))!;
        loaded.DisplayName.Should().Be("Ada Lovelace");
        loaded.Tier.Should().Be(LoyaltyTier.Gold);
    }

    [Fact]
    public async Task Stored_values_use_the_sqlite_friendly_representations()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var scope = host.NewScope();
        var database = scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database;

        // decimal 19.99 is stored as the INTEGER 1999 (cents): exact, sortable, summable.
        (await database.SqlQueryRaw<long>("SELECT UnitPriceAmount AS Value FROM OrderLines ORDER BY UnitPriceAmount DESC").ToListAsync())
            .Should().Equal(1999L, 850L);

        // DateTimeOffset is stored as UTC ticks (INTEGER); the status as its NAME.
        (await database.SqlQueryRaw<long>("SELECT CreatedAt AS Value FROM Orders").SingleAsync()).Should().Be(host.Clock.UtcNow.UtcTicks);
        (await database.SqlQueryRaw<string>("SELECT Status AS Value FROM Orders").SingleAsync()).Should().Be("Draft");
    }
}
