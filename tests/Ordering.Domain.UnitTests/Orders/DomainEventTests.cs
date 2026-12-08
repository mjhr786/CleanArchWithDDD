using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Orders;

/// <summary>An aggregate announces what happened. Each behaviour raises its event; a rejected behaviour raises none.</summary>
public class DomainEventTests
{
    [Fact]
    public void starting_a_draft_raises_OrderDraftStarted()
    {
        var customerId = Ordering.Domain.Customers.CustomerId.New();
        var orderId = OrderId.New();

        var order = Order.StartDraft(orderId, customerId, Now);

        order.DomainEvents.Should().ContainSingle().Which.Should().Be(new OrderDraftStarted(orderId, customerId, Now));
    }

    [Fact]
    public void adding_a_line_raises_OrderLineAdded_with_the_price_snapshot()
    {
        var order = AnOrder().Build();

        var lineId = order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(2), GenerousLimit, Now).ShouldSucceed();

        var raised = order.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<OrderLineAdded>().Subject;
        raised.OrderId.Should().Be(order.Id);
        raised.OrderLineId.Should().Be(lineId);
        raised.Sku.Should().Be(SkuOf("MUG-WHITE"));
        raised.Quantity.Should().Be(Qty(2));
        raised.UnitPrice.Should().Be(Usd(5m));
        raised.OccurredAt.Should().Be(Now);
    }

    [Fact]
    public void changing_a_quantity_raises_OrderLineQuantityChanged_with_old_and_new_values()
    {
        var order = AnOrder().WithLine(quantity: 2).Build();
        var line = order.Lines.Single();

        order.ChangeLineQuantity(line.Id, Qty(5), GenerousLimit, Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should()
            .Be(new OrderLineQuantityChanged(order.Id, line.Id, Qty(2), Qty(5), Now));
    }

    [Fact]
    public void setting_the_same_quantity_again_raises_nothing()
    {
        var order = AnOrder().WithLine(quantity: 2).Build();

        order.ChangeLineQuantity(order.Lines.Single().Id, Qty(2), GenerousLimit, Now).ShouldSucceed();

        order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void removing_a_line_raises_OrderLineRemoved()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE").Build();
        var line = order.Lines.Single();

        order.RemoveLine(line.Id, Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should()
            .Be(new OrderLineRemoved(order.Id, line.Id, SkuOf("MUG-WHITE"), Now));
    }

    [Fact]
    public void setting_the_shipping_address_raises_ShippingAddressSet()
    {
        var order = AnOrder().Build();

        order.SetShippingAddress(SomeAddress(), Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should().Be(new ShippingAddressSet(order.Id, Now));
    }

    [Fact]
    public void submitting_raises_OrderSubmitted_carrying_what_inventory_needs()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE", price: 5m, quantity: 3).WithShippingAddress().Build();

        order.Submit(GenerousLimit, Now).ShouldSucceed();

        var raised = order.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<OrderSubmitted>().Subject;
        raised.OrderId.Should().Be(order.Id);
        raised.CustomerId.Should().Be(order.CustomerId);
        raised.Total.Should().Be(Usd(15m));
        raised.Lines.Should().ContainSingle().Which.Should().Be(new SubmittedLine(SkuOf("MUG-WHITE"), Qty(3)));
    }

    [Fact]
    public void confirming_raises_OrderConfirmed()
    {
        var order = AnOrder().InStatus(OrderStatus.Submitted).Build();

        order.Confirm(Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should().Be(new OrderConfirmed(order.Id, Now));
    }

    [Fact]
    public void shipping_raises_OrderShipped()
    {
        var order = AnOrder().InStatus(OrderStatus.Confirmed).Build();

        order.Ship(Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should().Be(new OrderShipped(order.Id, Now));
    }

    [Fact]
    public void cancelling_raises_OrderCancelled_with_the_reason()
    {
        var order = AnOrder().InStatus(OrderStatus.Confirmed).Build();

        order.Cancel("  Out of stock  ", Now).ShouldSucceed();

        order.DomainEvents.Should().ContainSingle().Which.Should().Be(new OrderCancelled(order.Id, "Out of stock", Now));
    }

    [Fact]
    public void a_rejected_action_raises_no_event()
    {
        var order = AnOrder().WithLine().Build();

        order.Submit(GenerousLimit, Now).ShouldFailWith(OrderErrors.ShippingAddressRequired);

        order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void events_accumulate_in_the_order_they_happened_until_cleared()
    {
        var order = Order.StartDraft(OrderId.New(), Ordering.Domain.Customers.CustomerId.New(), Now);
        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();
        order.SetShippingAddress(SomeAddress(), Now).ShouldSucceed();
        order.Submit(GenerousLimit, Now).ShouldSucceed();

        order.DomainEvents.Select(e => e.GetType()).Should().Equal(
            typeof(OrderDraftStarted), typeof(OrderLineAdded), typeof(ShippingAddressSet), typeof(OrderSubmitted));

        order.ClearDomainEvents();

        order.DomainEvents.Should().BeEmpty();
    }
}
