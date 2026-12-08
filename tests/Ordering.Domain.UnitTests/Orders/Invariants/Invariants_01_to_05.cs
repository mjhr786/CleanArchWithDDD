using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Orders.Invariants;

/// <summary>INV-ORD-01: a submitted order has at least one line. A draft may be empty.</summary>
public class INV_ORD_01_SubmittedOrderHasLines
{
    [Fact]
    public void INV_ORD_01_a_draft_may_be_empty()
    {
        var order = AnOrder().Build();

        order.Lines.Should().BeEmpty();
        order.Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public void INV_ORD_01_submitting_an_order_without_lines_is_rejected()
    {
        var order = AnOrder().WithShippingAddress().Build();

        var result = order.Submit(GenerousLimit, Now);

        result.ShouldFailWith(OrderErrors.EmptyOrder);
        order.Status.Should().Be(OrderStatus.Draft, "a rejected Submit changes nothing");
    }

    [Fact]
    public void INV_ORD_01_submitting_an_order_with_a_line_succeeds_and_keeps_its_lines()
    {
        var order = AnOrder().WithLine().WithShippingAddress().Build();

        order.Submit(GenerousLimit, Now).ShouldSucceed();

        order.Status.Should().Be(OrderStatus.Submitted);
        order.Lines.Should().HaveCount(1);
    }

    [Fact]
    public void INV_ORD_01_a_submitted_order_can_never_lose_its_last_line()
    {
        var order = AnOrder().WithLine().InStatus(OrderStatus.Submitted).Build();
        var onlyLine = order.Lines.Single();

        order.RemoveLine(onlyLine.Id, Now).ShouldFailWith(OrderErrors.OrderNotEditable);

        order.Lines.Should().HaveCount(1);
    }
}

/// <summary>INV-ORD-02: every quantity is greater than zero.</summary>
public class INV_ORD_02_QuantityIsPositive
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void INV_ORD_02_a_quantity_of_zero_or_less_cannot_exist(int value)
    {
        Quantity.Create(value).ShouldFailWith(SharedErrors.InvalidQuantity);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(250)]
    public void INV_ORD_02_a_positive_quantity_is_accepted(int value)
    {
        Quantity.Create(value).ShouldSucceed().Value.Should().Be(value);
    }

    [Fact]
    public void INV_ORD_02_a_line_added_to_an_order_always_has_a_positive_quantity()
    {
        var order = AnOrder().Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(3), GenerousLimit, Now).ShouldSucceed();

        order.Lines.Should().OnlyContain(line => line.Quantity.Value > 0);
    }

    [Fact]
    public void INV_ORD_02_changing_a_quantity_keeps_it_positive()
    {
        var order = AnOrder().WithLine(quantity: 2).Build();
        var line = order.Lines.Single();

        order.ChangeLineQuantity(line.Id, Qty(7), GenerousLimit, Now).ShouldSucceed();

        order.Lines.Single().Quantity.Value.Should().Be(7);
    }
}

/// <summary>INV-ORD-03: all lines share one currency, fixed by the first line.</summary>
public class INV_ORD_03_OneCurrencyPerOrder
{
    [Fact]
    public void INV_ORD_03_adding_a_line_in_another_currency_is_rejected()
    {
        var order = AnOrder().WithLine(currency: "USD").Build();

        var result = order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Eur(5m), Qty(1), GenerousLimit, Now);

        result.ShouldFailWith(OrderErrors.CurrencyMismatch);
        order.Lines.Should().HaveCount(1, "the rejected line was not added");
    }

    [Fact]
    public void INV_ORD_03_a_second_line_in_the_same_currency_is_accepted()
    {
        var order = AnOrder().WithLine(currency: "USD").Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        order.Currency.Should().Be(Currency.Usd);
    }

    [Fact]
    public void INV_ORD_03_the_first_line_decides_the_currency()
    {
        var order = AnOrder().Build();
        order.Currency.Should().BeNull("an empty draft has no currency yet");

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Eur(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        order.Currency.Should().Be(Currency.Eur);
    }

    [Fact]
    public void INV_ORD_03_the_currency_is_released_when_the_draft_becomes_empty()
    {
        var order = AnOrder().WithLine(currency: "USD").Build();
        order.RemoveLine(order.Lines.Single().Id, Now).ShouldSucceed();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Eur(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        order.Currency.Should().Be(Currency.Eur);
    }
}

/// <summary>INV-ORD-04: the total never exceeds the configured limit.</summary>
public class INV_ORD_04_TotalStaysWithinLimit
{
    private static readonly OrderLimits Limit100 = OrderLimits.Of(100m);

    [Fact]
    public void INV_ORD_04_adding_a_line_that_pushes_the_total_over_the_limit_is_rejected()
    {
        var order = AnOrder().Build();

        var result = order.AddLine(ProductId.New(), SkuOf("TV-55"), "TV", Usd(100.01m), Qty(1), Limit100, Now);

        result.ShouldFailWith(OrderErrors.OrderLimitExceeded);
        order.Lines.Should().BeEmpty();
    }

    [Fact]
    public void INV_ORD_04_a_total_exactly_at_the_limit_is_accepted()
    {
        var order = AnOrder().Build();

        order.AddLine(ProductId.New(), SkuOf("TV-55"), "TV", Usd(50m), Qty(2), Limit100, Now).ShouldSucceed();

        order.Total.Should().Be(Usd(100m));
    }

    [Fact]
    public void INV_ORD_04_raising_a_quantity_beyond_the_limit_is_rejected()
    {
        var order = AnOrder().WithLine(price: 40m, quantity: 2).Build();
        var line = order.Lines.Single();

        order.ChangeLineQuantity(line.Id, Qty(3), Limit100, Now).ShouldFailWith(OrderErrors.OrderLimitExceeded);

        order.Lines.Single().Quantity.Value.Should().Be(2);
    }

    [Fact]
    public void INV_ORD_04_the_limit_is_checked_again_on_submit_because_it_may_have_been_lowered()
    {
        var order = AnOrder().WithLine(price: 80m).WithShippingAddress().Build();

        var result = order.Submit(OrderLimits.Of(50m), Now);

        result.ShouldFailWith(OrderErrors.OrderLimitExceeded);
        order.Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public void INV_ORD_04_lowering_a_quantity_is_allowed_even_when_the_order_is_over_a_lowered_limit()
    {
        var order = AnOrder().WithLine(price: 40m, quantity: 3).Build();
        var line = order.Lines.Single();

        order.ChangeLineQuantity(line.Id, Qty(2), OrderLimits.Of(50m), Now).ShouldSucceed();

        order.Total.Should().Be(Usd(80m));
    }

    [Fact]
    public void INV_ORD_04_a_limit_that_is_not_positive_is_a_configuration_bug_and_throws()
    {
        var create = () => OrderLimits.Of(0m);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }
}

/// <summary>INV-ORD-05: lines and shipping address change only in Draft.</summary>
public class INV_ORD_05_OnlyDraftsAreEditable
{
    public static TheoryData<OrderStatus> NonDraftStatuses => new()
    {
        OrderStatus.Submitted,
        OrderStatus.Confirmed,
        OrderStatus.Shipped,
        OrderStatus.Cancelled,
    };

    [Theory]
    [MemberData(nameof(NonDraftStatuses))]
    public void INV_ORD_05_adding_a_line_is_rejected_unless_the_order_is_a_draft(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now)
            .ShouldFailWith(OrderErrors.OrderNotEditable);
    }

    [Theory]
    [MemberData(nameof(NonDraftStatuses))]
    public void INV_ORD_05_changing_a_quantity_is_rejected_unless_the_order_is_a_draft(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.ChangeLineQuantity(order.Lines.First().Id, Qty(9), GenerousLimit, Now)
            .ShouldFailWith(OrderErrors.OrderNotEditable);
    }

    [Theory]
    [MemberData(nameof(NonDraftStatuses))]
    public void INV_ORD_05_removing_a_line_is_rejected_unless_the_order_is_a_draft(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.RemoveLine(order.Lines.First().Id, Now).ShouldFailWith(OrderErrors.OrderNotEditable);
    }

    [Theory]
    [MemberData(nameof(NonDraftStatuses))]
    public void INV_ORD_05_changing_the_shipping_address_is_rejected_unless_the_order_is_a_draft(OrderStatus status)
    {
        var order = AnOrder().InStatus(status).Build();

        order.SetShippingAddress(SomeAddress(), Now).ShouldFailWith(OrderErrors.OrderNotEditable);
    }

    [Fact]
    public void INV_ORD_05_a_draft_can_be_edited_freely()
    {
        var order = AnOrder().WithLine().Build();

        order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();
        order.SetShippingAddress(SomeAddress(), Now).ShouldSucceed();
        order.RemoveLine(order.Lines.First().Id, Now).ShouldSucceed();
    }
}
