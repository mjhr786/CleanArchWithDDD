using System.Reflection;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Orders.Invariants;

/// <summary>INV-ORD-06: status changes follow only the allowed transitions; no public way to set it. (Every state x action pair: see StateMachineTests.)</summary>
public class INV_ORD_06_StatusOnlyMovesThroughTransitions
{
    [Fact]
    public void INV_ORD_06_status_has_no_public_setter()
    {
        var setter = typeof(Order).GetProperty(nameof(Order.Status))!.SetMethod;

        (setter is null || !setter.IsPublic).Should().BeTrue();
    }

    [Fact]
    public void INV_ORD_06_a_new_order_starts_as_a_draft()
    {
        AnOrder().Build().Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public void INV_ORD_06_a_rejected_transition_leaves_the_status_unchanged()
    {
        var order = AnOrder().InStatus(OrderStatus.Shipped).Build();

        order.Confirm(Now).ShouldFailWith("InvalidStateTransition");

        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Fact]
    public void INV_ORD_06_the_happy_path_walks_draft_submitted_confirmed_shipped()
    {
        var order = AnOrder().WithLine().WithShippingAddress().Build();

        order.Submit(GenerousLimit, Now).ShouldSucceed();
        order.Status.Should().Be(OrderStatus.Submitted);
        order.Confirm(Now).ShouldSucceed();
        order.Status.Should().Be(OrderStatus.Confirmed);
        order.Ship(Now).ShouldSucceed();
        order.Status.Should().Be(OrderStatus.Shipped);
    }
}

/// <summary>INV-ORD-07: cancel is allowed only before Shipped, and needs a reason.</summary>
public class INV_ORD_07_CancelOnlyBeforeShippedWithReason
{
    [Theory]
    [InlineData(OrderStatus.Draft)]
    [InlineData(OrderStatus.Submitted)]
    [InlineData(OrderStatus.Confirmed)]
    public void INV_ORD_07_an_order_can_be_cancelled_until_it_ships(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.Cancel("Ordered by mistake", Now).ShouldSucceed();

        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancellationReason!.Text.Should().Be("Ordered by mistake");
    }

    [Fact]
    public void INV_ORD_07_a_shipped_order_cannot_be_cancelled()
    {
        var order = AnOrder().InStatus(OrderStatus.Shipped).Build();

        order.Cancel("Too late", Now).ShouldFailWith(OrderErrors.OrderAlreadyShipped);

        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void INV_ORD_07_cancelling_without_a_reason_is_rejected(string? reason)
    {
        var order = AnOrder().InStatus(OrderStatus.Submitted).Build();

        order.Cancel(reason, Now).ShouldFailWith(OrderErrors.CancellationReasonRequired);

        order.Status.Should().Be(OrderStatus.Submitted, "a cancel without a reason changes nothing");
    }

    [Fact]
    public void INV_ORD_07_a_reason_longer_than_the_limit_is_rejected()
    {
        var order = AnOrder().Build();

        order.Cancel(new string('x', CancellationReason.MaxLength + 1), Now)
            .ShouldFailWith(OrderErrors.CancellationReasonTooLong);
    }
}

/// <summary>INV-ORD-08: a line's unit price is a snapshot, set once and never changed.</summary>
public class INV_ORD_08_PriceIsASnapshot
{
    [Fact]
    public void INV_ORD_08_a_line_has_no_way_to_change_its_unit_price()
    {
        var setter = typeof(OrderLine).GetProperty(nameof(OrderLine.UnitPrice))!.SetMethod;

        setter.Should().BeNull("price is set once in the constructor");
    }

    [Fact]
    public void INV_ORD_08_the_price_is_copied_onto_the_line_when_it_is_added()
    {
        var order = AnOrder().Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(12.50m), Qty(2), GenerousLimit, Now).ShouldSucceed();

        var line = order.Lines.Single();
        line.UnitPrice.Should().Be(Usd(12.50m));
        line.ProductName.Should().Be("Mug");
    }

    [Fact]
    public void INV_ORD_08_changing_the_quantity_keeps_the_original_price()
    {
        var order = AnOrder().WithLine(price: 9.99m, quantity: 1).Build();

        order.ChangeLineQuantity(order.Lines.Single().Id, Qty(4), GenerousLimit, Now).ShouldSucceed();

        order.Lines.Single().UnitPrice.Should().Be(Usd(9.99m));
    }

    [Fact]
    public void INV_ORD_08_removing_and_re_adding_a_line_takes_a_new_snapshot()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE", price: 5m).Build();
        order.RemoveLine(order.Lines.Single().Id, Now).ShouldSucceed();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(6m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        order.Lines.Single().UnitPrice.Should().Be(Usd(6m));
    }
}

/// <summary>INV-ORD-09: one line per SKU.</summary>
public class INV_ORD_09_OneLinePerSku
{
    [Fact]
    public void INV_ORD_09_adding_a_sku_that_is_already_on_the_order_is_rejected()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE").Build();

        var result = order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now);

        result.ShouldFailWith(OrderErrors.DuplicateSku);
        order.Lines.Should().HaveCount(1);
    }

    [Fact]
    public void INV_ORD_09_sku_comparison_ignores_letter_case()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE").Build();

        order.AddLine(ProductId.New(), SkuOf("mug-white"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now)
            .ShouldFailWith(OrderErrors.DuplicateSku);
    }

    [Fact]
    public void INV_ORD_09_different_skus_get_their_own_lines()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE").Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-BLACK"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        order.Lines.Should().HaveCount(2);
    }

    [Fact]
    public void INV_ORD_09_a_sku_can_be_added_again_after_its_line_was_removed()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE").Build();
        order.RemoveLine(order.Lines.Single().Id, Now).ShouldSucceed();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();
    }
}

/// <summary>INV-ORD-10: submit needs a shipping address.</summary>
public class INV_ORD_10_SubmitNeedsAShippingAddress
{
    [Fact]
    public void INV_ORD_10_submitting_without_a_shipping_address_is_rejected()
    {
        var order = AnOrder().WithLine().Build();

        order.Submit(GenerousLimit, Now).ShouldFailWith(OrderErrors.ShippingAddressRequired);

        order.Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public void INV_ORD_10_submitting_with_a_shipping_address_succeeds()
    {
        var order = AnOrder().WithLine().WithShippingAddress().Build();

        order.Submit(GenerousLimit, Now).ShouldSucceed();

        order.ShippingAddress.Should().Be(SomeAddress());
    }

    [Fact]
    public void INV_ORD_10_a_draft_may_replace_its_shipping_address()
    {
        var order = AnOrder().WithLine().WithShippingAddress().Build();
        var other = ShippingAddress.Create("Grace Example", "2 Other Road", null, "Shelbyville", "54321", "US").ShouldSucceed();

        order.SetShippingAddress(other, Now).ShouldSucceed();

        order.ShippingAddress.Should().Be(other);
    }
}

/// <summary>INV-ORD-11: totals are derived from the lines and never stored independently.</summary>
public class INV_ORD_11_TotalsAreDerived
{
    [Fact]
    public void INV_ORD_11_a_line_total_is_unit_price_times_quantity()
    {
        var order = AnOrder().WithLine(price: 2.50m, quantity: 4).Build();

        order.Lines.Single().LineTotal.Should().Be(Usd(10m));
    }

    [Fact]
    public void INV_ORD_11_the_order_total_is_the_sum_of_its_line_totals()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE", price: 2.50m, quantity: 4).WithLine(sku: "MUG-BLACK", price: 3m, quantity: 2).Build();

        order.Total.Should().Be(Usd(16m));
    }

    [Fact]
    public void INV_ORD_11_the_total_follows_every_change_to_the_lines()
    {
        var order = AnOrder().WithLine(sku: "MUG-WHITE", price: 5m, quantity: 1).WithLine(sku: "MUG-BLACK", price: 7m, quantity: 1).Build();
        var white = order.Lines.First(line => line.Sku.Value == "MUG-WHITE");
        var black = order.Lines.First(line => line.Sku.Value == "MUG-BLACK");

        order.ChangeLineQuantity(white.Id, Qty(3), GenerousLimit, Now).ShouldSucceed();
        order.Total.Should().Be(Usd(22m));

        order.RemoveLine(black.Id, Now).ShouldSucceed();
        order.Total.Should().Be(Usd(15m));
    }

    [Fact]
    public void INV_ORD_11_an_order_without_lines_has_no_total()
    {
        AnOrder().Build().Total.Should().BeNull();
    }

    [Fact]
    public void INV_ORD_11_totals_cannot_be_set_from_outside()
    {
        typeof(Order).GetProperty(nameof(Order.Total))!.SetMethod.Should().BeNull();
        typeof(OrderLine).GetProperty(nameof(OrderLine.LineTotal))!.SetMethod.Should().BeNull();
    }
}

/// <summary>INV-ORD-12: OrderId and CustomerId never change after creation.</summary>
public class INV_ORD_12_IdentityIsFixed
{
    [Fact]
    public void INV_ORD_12_identity_has_no_setters()
    {
        typeof(Order).GetProperty(nameof(Order.Id))!.SetMethod.Should().BeNull();
        typeof(Order).GetProperty(nameof(Order.CustomerId))!.SetMethod.Should().BeNull();
    }

    [Fact]
    public void INV_ORD_12_identity_survives_the_whole_life_of_the_order()
    {
        var customerId = CustomerId.New();
        var id = OrderId.New();
        var order = Order.StartDraft(id, customerId, Now);
        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();
        order.SetShippingAddress(SomeAddress(), Now).ShouldSucceed();
        order.Submit(GenerousLimit, Now).ShouldSucceed();
        order.Confirm(Now).ShouldSucceed();
        order.Ship(Now).ShouldSucceed();

        order.Id.Should().Be(id);
        order.CustomerId.Should().Be(customerId);
    }

    [Fact]
    public void INV_ORD_12_an_order_cannot_start_without_identity()
    {
        var withoutOrderId = () => Order.StartDraft(default, CustomerId.New(), Now);
        var withoutCustomer = () => Order.StartDraft(OrderId.New(), default, Now);

        withoutOrderId.Should().Throw<ArgumentException>();
        withoutCustomer.Should().Throw<ArgumentException>();
    }
}

/// <summary>INV-ORD-13: Ship requires Confirmed; Confirm requires Submitted.</summary>
public class INV_ORD_13_ShipNeedsConfirmedConfirmNeedsSubmitted
{
    [Theory]
    [InlineData(OrderStatus.Draft)]
    [InlineData(OrderStatus.Submitted)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled)]
    public void INV_ORD_13_ship_is_rejected_unless_the_order_is_confirmed(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.Ship(Now).ShouldFailWith("InvalidStateTransition");
    }

    [Fact]
    public void INV_ORD_13_ship_succeeds_for_a_confirmed_order()
    {
        var order = AnOrder().InStatus(OrderStatus.Confirmed).Build();

        order.Ship(Now).ShouldSucceed();
    }

    [Theory]
    [InlineData(OrderStatus.Draft)]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled)]
    public void INV_ORD_13_confirm_is_rejected_unless_the_order_is_submitted(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.Confirm(Now).ShouldFailWith("InvalidStateTransition");
    }

    [Fact]
    public void INV_ORD_13_confirm_succeeds_for_a_submitted_order()
    {
        var order = AnOrder().InStatus(OrderStatus.Submitted).Build();

        order.Confirm(Now).ShouldSucceed();
    }

    [Fact]
    public void INV_ORD_13_a_draft_cannot_skip_submitted()
    {
        var order = AnOrder().WithLine().WithShippingAddress().Build();

        order.Confirm(Now).ShouldFailWith("InvalidStateTransition");
        order.Ship(Now).ShouldFailWith("InvalidStateTransition");
        order.Status.Should().Be(OrderStatus.Draft);
    }
}
