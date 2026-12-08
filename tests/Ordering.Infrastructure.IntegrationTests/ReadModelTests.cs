using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.IntegrationTests.Support;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// The read side: projections straight into DTOs. The two things worth proving are the SHAPE of what comes back and that
/// no aggregate was loaded (an empty change tracker is the evidence: a loaded, tracked Order would be in it).
/// </summary>
public class ReadModelTests
{
    [Fact]
    public async Task GetById_projects_the_order_into_a_dto_without_loading_the_aggregate()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var scope = host.NewScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var dto = await scope.ServiceProvider.GetRequiredService<IOrderReadRepository>().GetByIdAsync(order.Id.Value, CancellationToken.None);

        dto.Should().NotBeNull();
        dto!.Id.Should().Be(order.Id.Value);
        dto.CustomerId.Should().Be(order.CustomerId.Value);
        dto.Status.Should().Be("Draft");
        dto.Currency.Should().Be("USD");
        dto.Total.Should().Be(48.48m);
        dto.CancellationReason.Should().BeNull();
        dto.ShippingAddress.Should().Be(new Ordering.Application.Orders.Dtos.ShippingAddressDto("Ada Lovelace", "1 Analytical St", "Flat 2", "London", "N1 9GU", "GB"));
        dto.Lines.Should().HaveCount(2);
        dto.Lines.Single(line => line.Sku == "TSHIRT-BLUE-M").Should().Match<Ordering.Application.Orders.Dtos.OrderLineDto>(
            line => line.UnitPrice == 19.99m && line.Quantity == 2 && line.LineTotal == 39.98m && line.ProductName == "Blue T-Shirt");
        dbContext.ChangeTracker.Entries().Should().BeEmpty("a projection must not track, let alone materialise, an Order");
    }

    [Fact]
    public async Task GetById_returns_null_for_an_unknown_order_and_an_empty_draft_has_no_address_no_currency_and_zero_total()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var empty = Order.StartDraft(OrderId.New(), CustomerId.New(), host.Clock.UtcNow);
        await host.SaveAsync(empty);

        await using var scope = host.NewScope();
        var reads = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();

        (await reads.GetByIdAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
        var dto = (await reads.GetByIdAsync(empty.Id.Value, CancellationToken.None))!;
        dto.ShippingAddress.Should().BeNull();
        dto.Currency.Should().BeNull();
        dto.Total.Should().Be(0m);
        dto.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task List_pages_newest_first_with_totals_counts_and_only_the_customers_own_orders()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var customer = CustomerId.New();
        var created = new List<Order>();
        for (var i = 0; i < 5; i++)
        {
            host.Clock.Advance(TimeSpan.FromMinutes(1));
            var order = Samples.DraftWithTwoLines(host.Clock.UtcNow, customer);
            created.Add(order);
            await host.SaveAsync(order);
        }

        await host.SaveAsync(Samples.DraftWithTwoLines(host.Clock.UtcNow)); // somebody else's order

        await using var scope = host.NewScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var reads = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();

        var page1 = await reads.ListForCustomerAsync(customer.Value, 1, 2, CancellationToken.None);
        var page3 = await reads.ListForCustomerAsync(customer.Value, 3, 2, CancellationToken.None);

        page1.TotalCount.Should().Be(5);
        page1.TotalPages.Should().Be(3);
        page1.Items.Select(item => item.Id).Should().Equal(created[4].Id.Value, created[3].Id.Value);
        page1.Items.Should().OnlyContain(item => item.Total == 48.48m && item.LineCount == 2 && item.Currency == "USD" && item.Status == "Draft");
        page3.Items.Select(item => item.Id).Should().Equal(created[0].Id.Value);
        dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Orders_created_at_the_same_instant_keep_a_stable_order_across_pages_with_no_duplicates_or_gaps()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var customer = CustomerId.New();

        // The clock does NOT advance: every order has the SAME CreatedAt, so only the tie-breaker (the id) decides.
        var orders = Enumerable.Range(0, 7).Select(_ => Samples.DraftWithTwoLines(host.Clock.UtcNow, customer)).ToArray();
        await host.SaveAsync(orders);

        await using var scope = host.NewScope();
        var reads = scope.ServiceProvider.GetRequiredService<IOrderReadRepository>();
        var seen = new List<Guid>();
        for (var page = 1; page <= 4; page++)
        {
            seen.AddRange((await reads.ListForCustomerAsync(customer.Value, page, 2, CancellationToken.None)).Items.Select(item => item.Id));
        }

        seen.Should().HaveCount(7).And.OnlyHaveUniqueItems();
        seen.Should().BeEquivalentTo(orders.Select(order => order.Id.Value));

        // Deterministic: asking again gives the identical sequence.
        var again = new List<Guid>();
        for (var page = 1; page <= 4; page++)
        {
            again.AddRange((await reads.ListForCustomerAsync(customer.Value, page, 2, CancellationToken.None)).Items.Select(item => item.Id));
        }

        again.Should().Equal(seen);
    }

    [Fact]
    public async Task A_customer_without_orders_gets_an_empty_page()
    {
        await using var host = await OrderingTestHost.CreateAsync();

        await using var scope = host.NewScope();
        var page = await scope.ServiceProvider.GetRequiredService<IOrderReadRepository>().ListForCustomerAsync(Guid.NewGuid(), 1, 20, CancellationToken.None);

        page.Items.Should().BeEmpty();
        page.TotalCount.Should().Be(0);
        page.TotalPages.Should().Be(0);
    }
}
