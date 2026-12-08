using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Support;

/// <summary>
/// Builds orders in a chosen state through the REAL public API (never by poking fields), so a "given a confirmed order"
/// step cannot cheat. Domain events from the set-up are cleared, so a test sees only the events of its own action.
/// </summary>
internal sealed class OrderBuilder
{
    private readonly List<(string Sku, decimal Price, int Quantity, string CurrencyCode)> _lines = [];
    private bool _withAddress;
    private OrderStatus _status = OrderStatus.Draft;
    private CustomerId _customerId = CustomerId.New();

    public static OrderBuilder AnOrder() => new();

    public OrderBuilder ForCustomer(CustomerId customerId)
    {
        _customerId = customerId;
        return this;
    }

    public OrderBuilder WithLine(string sku = "TSHIRT-RED-M", decimal price = 10m, int quantity = 1, string currency = "USD")
    {
        _lines.Add((sku, price, quantity, currency));
        return this;
    }

    public OrderBuilder WithShippingAddress()
    {
        _withAddress = true;
        return this;
    }

    /// <summary>Moves the order to this status (adding a line and an address if the status needs them).</summary>
    public OrderBuilder InStatus(OrderStatus status)
    {
        _status = status;
        return this;
    }

    public Order Build()
    {
        var order = Order.StartDraft(OrderId.New(), _customerId, Now);

        var lines = _lines.Count == 0 && _status != OrderStatus.Draft ? [("TSHIRT-RED-M", 10m, 1, "USD")] : _lines;
        foreach (var (sku, price, quantity, currencyCode) in lines)
        {
            var money = Money.Create(price, Currency.Create(currencyCode).ShouldSucceed()).ShouldSucceed();
            order.AddLine(ProductId.New(), SkuOf(sku), "Some product", money, Qty(quantity), GenerousLimit, Now).ShouldSucceed();
        }

        if (_withAddress || _status != OrderStatus.Draft)
        {
            order.SetShippingAddress(SomeAddress(), Now).ShouldSucceed();
        }

        if (_status is OrderStatus.Submitted or OrderStatus.Confirmed or OrderStatus.Shipped)
        {
            order.Submit(GenerousLimit, Now).ShouldSucceed();
        }

        if (_status is OrderStatus.Confirmed or OrderStatus.Shipped)
        {
            order.Confirm(Now).ShouldSucceed();
        }

        if (_status == OrderStatus.Shipped)
        {
            order.Ship(Now).ShouldSucceed();
        }

        if (_status == OrderStatus.Cancelled)
        {
            order.Cancel("Customer changed their mind", Now).ShouldSucceed();
        }

        order.ClearDomainEvents();
        return order;
    }
}
