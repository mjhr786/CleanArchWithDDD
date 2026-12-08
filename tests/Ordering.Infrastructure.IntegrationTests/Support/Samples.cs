using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;

namespace Ordering.Infrastructure.IntegrationTests.Support;

/// <summary>Builds domain objects for tests the same way production code does: through the aggregate's own methods.</summary>
internal static class Samples
{
    public static readonly OrderLimits Limits = OrderLimits.Of(10_000m);

    public static ShippingAddress Address() =>
        ShippingAddress.Create("Ada Lovelace", "1 Analytical St", "Flat 2", "London", "N1 9GU", "GB").Value;

    public static Money Usd(decimal amount) => Money.Create(amount, Currency.Usd).Value;

    public static Quantity Qty(int value) => Quantity.Create(value).Value;

    /// <summary>A draft with two lines and an address, ready to be saved or submitted.</summary>
    public static Order DraftWithTwoLines(DateTimeOffset now, CustomerId? customerId = null)
    {
        var order = Order.StartDraft(OrderId.New(), customerId ?? CustomerId.New(), now);
        order.AddLine(ProductId.New(), Sku.Create("TSHIRT-BLUE-M").Value, "Blue T-Shirt", Usd(19.99m), Qty(2), Limits, now).IsSuccess.Should().BeTrue();
        order.AddLine(ProductId.New(), Sku.Create("MUG-WHITE").Value, "White Mug", Usd(8.50m), Qty(1), Limits, now).IsSuccess.Should().BeTrue();
        order.SetShippingAddress(Address(), now).IsSuccess.Should().BeTrue();
        return order;
    }

    public static async Task SaveAsync(this OrderingTestHost host, params Order[] orders)
    {
        await using var scope = host.NewScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        foreach (var order in orders)
        {
            repository.Add(order);
        }

        (await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None)).IsSuccess.Should().BeTrue();
    }
}
