using Integration.Tests.Support;
using Inventory.Domain.Reservations;
using Ordering.Application.Fulfillment;
using Shared.Contracts.Inventory;
using Shared.Contracts.Ordering;

namespace Integration.Tests;

/// <summary>
/// The saga end to end, across both contexts, both databases and the bus (docs/07-integration/saga-and-eventual-consistency.md).
/// Every test is deterministic: the test calls the outbox pollers, the bus and the timeout job ITSELF, in the order it wants.
/// </summary>
public class FulfillmentFlowTests : FlowTestBase
{
    [Fact]
    public async Task Happy_path_order_is_confirmed_stock_is_reserved_and_the_saga_completes()
    {
        await StockAsync(Tshirt, 10);

        var orderId = await SubmitOrderAsync((TshirtProduct, 2));

        // Eventual consistency, made visible: the order is only Submitted until the messages have travelled.
        (await OrderAsync(orderId)).Status.Should().Be("Submitted");
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.AwaitingReservation);
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0);

        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        var stock = await StockLevelAsync(Tshirt);
        stock.Should().BeEquivalentTo(new Inventory.Application.Stock.Dtos.StockLevelDto(Tshirt, OnHand: 10, Reserved: 2, Available: 8));
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.Completed);
        (await ReservationAsync(orderId))!.Status.Should().Be(ReservationStatus.Reserved);
        Factory.Bus.DeadLetters.Should().BeEmpty();
        Factory.Bus.Published.Select(message => message.CorrelationId).Distinct().Should().ContainSingle(
            "one business conversation, one correlation id, across both contexts");
        Factory.Bus.Published.Select(message => message.GetType()).Should().Equal(
            typeof(OrderSubmittedIntegrationEvent),
            typeof(StockReservedIntegrationEvent));
    }

    [Fact]
    public async Task Insufficient_stock_cancels_the_order_with_a_reason_and_leaves_nothing_reserved()
    {
        await StockAsync(Tshirt, 1);

        var orderId = await SubmitOrderAsync((TshirtProduct, 3));
        await Factory.DrainAsync();

        var order = await OrderAsync(orderId);
        order.Status.Should().Be("Cancelled");
        order.CancellationReason.Should().Contain("InsufficientStock").And.Contain(Tshirt);
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0);
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.Failed);
        (await ReservationAsync(orderId))!.Status.Should().Be(ReservationStatus.Failed);
        Factory.Bus.Published.OfType<StockReservationFailedIntegrationEvent>().Should().ContainSingle()
            .Which.Reason.Should().Be(StockReservationFailureReason.InsufficientStock);
    }

    [Fact]
    public async Task When_the_second_line_cannot_be_reserved_the_first_line_is_not_left_reserved()
    {
        await StockAsync(Tshirt, 10);
        await StockAsync(Mug, 1);

        var orderId = await SubmitOrderAsync((TshirtProduct, 2), (MugProduct, 5));
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");
        var tshirt = await StockLevelAsync(Tshirt);
        tshirt.Reserved.Should().Be(0, "line 1 was fine on its own, but the reservation is all-or-nothing");
        tshirt.Available.Should().Be(10);
        (await StockLevelAsync(Mug)).Reserved.Should().Be(0);

        var reservation = (await ReservationAsync(orderId))!;
        reservation.Status.Should().Be(ReservationStatus.Failed);
        reservation.FailedSku!.Value.Should().Be(Mug, "the failure names the line that caused it");
        reservation.Lines.Should().BeEmpty();
        Factory.Bus.Published.OfType<StockReservationFailedIntegrationEvent>().Single().Sku.Should().Be(Mug);
    }

    [Fact]
    public async Task A_reservation_for_an_unknown_sku_fails_with_its_own_reason()
    {
        // MUG-WHITE exists in the catalog but Inventory has never stocked it.
        var orderId = await SubmitOrderAsync((MugProduct, 1));
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");
        Factory.Bus.Published.OfType<StockReservationFailedIntegrationEvent>().Single().Reason.Should().Be(StockReservationFailureReason.UnknownSku);
    }

    [Fact]
    public async Task Late_cancellation_after_confirmation_releases_the_stock()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 4));
        await Factory.DrainAsync();
        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(4);

        await CancelOrderAsync(orderId, "Changed their mind before shipping");
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");
        (await StockLevelAsync(Tshirt)).Should().BeEquivalentTo(new Inventory.Application.Stock.Dtos.StockLevelDto(Tshirt, 10, 0, 10));
        (await ReservationAsync(orderId))!.Status.Should().Be(ReservationStatus.Released);
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.Cancelled);
    }

    [Fact]
    public async Task StockReserved_arriving_after_the_order_was_cancelled_releases_the_stock_instead_of_failing()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 1));

        // Inventory reserves, but its reply is still sitting in ITS outbox...
        await Factory.PublishOrderingOutboxAsync();
        await Factory.DeliverBusAsync();
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(1);

        // ...when the customer cancels. Ordering has not heard about the reservation yet.
        await CancelOrderAsync(orderId, "Customer cancelled while Inventory was working");
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.Cancelled);

        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled", "a late reservation must not resurrect a cancelled order");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0);
        (await ReservationAsync(orderId))!.Status.Should().Be(ReservationStatus.Released);
        Factory.Bus.DeadLetters.Should().BeEmpty("out-of-order is normal, not an error");
        Factory.Bus.Published.OfType<OrderCancelledIntegrationEvent>().Select(message => message.EventId).Distinct()
            .Should().HaveCount(2, "the cancellation, plus the release request Ordering sent when the late StockReserved arrived");
    }

    [Fact]
    public async Task OrderCancelled_delivered_before_OrderSubmitted_still_ends_with_nothing_reserved()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 3));
        await CancelOrderAsync(orderId, "Cancelled right after submitting");

        (await Factory.PublishOrderingOutboxAsync()).Should().Be(2);
        var cancelled = Factory.Bus.Published.OfType<OrderCancelledIntegrationEvent>().Single();
        var submitted = Factory.Bus.Published.OfType<OrderSubmittedIntegrationEvent>().Single();

        // Replay in the opposite order, with fresh message ids so the inbox lets them through: cancellation first, submission second.
        // The bus promises no ordering, so this is a legal delivery order. The reservation is made late, Ordering notices the
        // order is cancelled, and asks again for a release.
        await Factory.Bus.PublishAsync(cancelled with { EventId = Guid.NewGuid() }, CancellationToken.None);
        await Factory.Bus.PublishAsync(submitted with { EventId = Guid.NewGuid() }, CancellationToken.None);
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0);
    }

    [Fact]
    public async Task Timeout_cancels_the_order_when_no_reply_arrives_within_the_configured_period()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));

        // Nobody delivers anything: Inventory is "down".
        Factory.Clock.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        (await Factory.RunTimeoutJobAsync()).Should().Be(0, "one second before the deadline nothing fires");
        (await OrderAsync(orderId)).Status.Should().Be("Submitted");

        Factory.Clock.Advance(TimeSpan.FromSeconds(1));
        (await Factory.RunTimeoutJobAsync()).Should().Be(1);

        var order = await OrderAsync(orderId);
        order.Status.Should().Be("Cancelled");
        order.CancellationReason.Should().Contain("timed out");
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.TimedOut);
    }

    [Fact]
    public async Task A_reservation_that_finally_arrives_after_the_timeout_is_released()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));
        Factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await Factory.RunTimeoutJobAsync();
        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");

        await Factory.DrainAsync(); // Inventory comes back and works through its backlog

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0, "whatever Inventory reserved late was given back");
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.TimedOut);
    }

    [Fact]
    public async Task Two_orders_competing_for_the_last_unit_end_with_exactly_one_confirmed_and_one_cancelled()
    {
        await StockAsync(Mug, 1);

        var first = await SubmitOrderAsync((MugProduct, 1));
        var second = await SubmitOrderAsync((MugProduct, 1));
        await Factory.DrainAsync();

        var statuses = new[] { (await OrderAsync(first)).Status, (await OrderAsync(second)).Status };
        statuses.Should().BeEquivalentTo(["Confirmed", "Cancelled"]);
        (await StockLevelAsync(Mug)).Should().BeEquivalentTo(new Inventory.Application.Stock.Dtos.StockLevelDto(Mug, 1, 1, 0));
    }

    [Fact]
    public async Task A_stock_replenishment_after_a_failure_does_not_revive_the_cancelled_order()
    {
        var orderId = await SubmitOrderAsync((MugProduct, 1));
        await Factory.DrainAsync();
        (await OrderAsync(orderId)).Status.Should().Be("Cancelled");

        await StockAsync(Mug, 5);
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Cancelled", "a saga moves forward; it never reopens a decided outcome");
        (await StockLevelAsync(Mug)).Reserved.Should().Be(0);
    }
}
