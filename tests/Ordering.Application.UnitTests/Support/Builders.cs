using Ordering.Application.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Application.UnitTests.Support;

internal static class Builders
{
    public static readonly CustomerId Customer = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    public static Order Draft(InMemoryOrderRepository repository, bool clearEvents = true)
    {
        var order = Order.StartDraft(OrderId.New(), Customer, FixedClock.DefaultNow);
        if (clearEvents)
        {
            order.ClearDomainEvents();
        }

        repository.Seed(order);
        return order;
    }

    /// <summary>A draft with one line and an address: ready to submit.</summary>
    public static Order ReadyToSubmit(InMemoryOrderRepository repository, FakeCatalog catalog)
    {
        var order = Draft(repository, clearEvents: false);
        AddLine(order, catalog.Add("SKU-READY", 25m));
        var address = ShippingAddress.Create("Ada Lovelace", "1 Analytical St", null, "London", "N1 9GU", "gb").Value;
        order.SetShippingAddress(address, FixedClock.DefaultNow).ShouldSucceedHere();
        order.ClearDomainEvents();
        return order;
    }

    public static OrderLineId AddLine(Order order, CatalogProduct product, int quantity = 1) =>
        order.AddLine(product.ProductId, product.Sku, product.Name, product.UnitPrice, Quantity.Create(quantity).Value, OrderLimits.Of(10_000m), FixedClock.DefaultNow)
            .Value;

    public static void ShouldSucceedHere(this Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Test setup failed: {result.Error}");
        }
    }
}

public static class ResultTestExtensions
{
    /// <summary>Asserts the result failed and returns its error, so a test can compare it with the expected one.</summary>
    public static Error FailureOf<T>(this Result<T> result)
    {
        result.IsFailure.Should().BeTrue("the operation was expected to fail");
        return result.Error;
    }
}
