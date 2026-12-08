using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Ordering.Application.UnitTests.Support;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Shared.Contracts.Inventory;
using Shared.Contracts.Ordering;

namespace Ordering.Application.UnitTests.Fulfillment;

/// <summary>
/// The process manager on its own, with in-memory ports and a clock the test moves. Messages are built by hand, so every
/// "late", "duplicate" and "out of order" case is one line, not a distributed system.
/// </summary>
public class OrderFulfillmentProcessTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    private readonly InMemoryOrderRepository _orders = new();
    private readonly InMemoryFulfillmentStates _states = new();
    private readonly RecordingPublisher _publisher = new();
    private readonly FakeCatalog _catalog = new();
    private readonly MovableClock _clock = new();
    private readonly OrderFulfillmentProcess _process;

    public OrderFulfillmentProcessTests()
    {
        _process = new OrderFulfillmentProcess(_states, _orders, _publisher, _clock);
    }

    private async Task<Order> SubmittedOrderAsync()
    {
        var order = Builders.ReadyToSubmit(_orders, _catalog);
        order.Submit(OrderLimits.Of(10_000m), _clock.UtcNow).ShouldSucceedHere();

        // The unit-of-work adapter does this in production: hand the raised domain events to the handlers.
        var submitted = order.DomainEvents.OfType<OrderSubmitted>().Single();
        order.ClearDomainEvents();
        await _process.StartAsync(submitted, CancellationToken.None);
        _publisher.Published.Clear();
        return order;
    }

    private async Task CancelAsync(Order order, string reason)
    {
        order.Cancel(reason, _clock.UtcNow).ShouldSucceedHere();
        foreach (var cancelled in order.DomainEvents.OfType<OrderCancelled>())
        {
            await _process.OnOrderCancelledAsync(cancelled, CancellationToken.None);
        }

        order.ClearDomainEvents();
    }

    private StockReservedIntegrationEvent Reserved(Order order) =>
        new(Guid.NewGuid(), CorrelationOf(order), _clock.UtcNow, order.Id.Value, [new ReservedLine("SKU-READY", 1)]);

    private StockReservationFailedIntegrationEvent Failed(Order order) =>
        new(Guid.NewGuid(), CorrelationOf(order), _clock.UtcNow, order.Id.Value, StockReservationFailureReason.InsufficientStock, "SKU-READY");

    private Guid CorrelationOf(Order order) => _states.All.Single(state => state.Id == order.Id).CorrelationId;

    private OrderFulfillmentState StateOf(Order order) => _states.All.Single(state => state.Id == order.Id);

    [Fact]
    public async Task Starting_records_AwaitingReservation_and_asks_inventory_to_reserve()
    {
        var order = Builders.ReadyToSubmit(_orders, _catalog);
        order.Submit(OrderLimits.Of(10_000m), _clock.UtcNow).ShouldSucceedHere();

        await _process.StartAsync(order.DomainEvents.OfType<OrderSubmitted>().Single(), CancellationToken.None);

        var state = StateOf(order);
        state.Status.Should().Be(FulfillmentStatus.AwaitingReservation);
        state.StartedOn.Should().Be(_clock.UtcNow);
        var message = _publisher.Published.Should().ContainSingle().Subject.Should().BeOfType<OrderSubmittedIntegrationEvent>().Subject;
        message.CorrelationId.Should().Be(state.CorrelationId, "the conversation id is born here and travels with every message");
        message.OrderId.Should().Be(order.Id.Value);
    }

    [Fact]
    public async Task StockReserved_confirms_the_order_and_completes_the_process()
    {
        var order = await SubmittedOrderAsync();

        var result = await _process.OnStockReservedAsync(Reserved(order), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Confirmed);
        StateOf(order).Status.Should().Be(FulfillmentStatus.Completed);
        _publisher.Published.Should().BeEmpty("nothing needs undoing on the happy path");
    }

    [Fact]
    public async Task A_duplicate_StockReserved_changes_nothing_and_does_not_fail()
    {
        var order = await SubmittedOrderAsync();
        var message = Reserved(order);
        await _process.OnStockReservedAsync(message, CancellationToken.None);

        var again = await _process.OnStockReservedAsync(message, CancellationToken.None);

        again.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Confirmed);
        _publisher.Published.Should().BeEmpty("a repeat of a completed step must not trigger a release");
    }

    [Fact]
    public async Task StockReservationFailed_cancels_the_order_with_the_reason_and_marks_the_process_Failed()
    {
        var order = await SubmittedOrderAsync();

        var result = await _process.OnStockReservationFailedAsync(Failed(order), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancellationReason!.Text.Should().Contain("InsufficientStock").And.Contain("SKU-READY");
        StateOf(order).Status.Should().Be(FulfillmentStatus.Failed, "the specific end status wins over the generic Cancelled");
    }

    [Fact]
    public async Task Cancelling_always_tells_inventory_so_it_can_release()
    {
        var order = await SubmittedOrderAsync();

        await CancelAsync(order, "Customer changed their mind");

        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<OrderCancelledIntegrationEvent>()
            .Which.OrderId.Should().Be(order.Id.Value);
        StateOf(order).Status.Should().Be(FulfillmentStatus.Cancelled);
    }

    [Fact]
    public async Task Late_cancellation_after_confirmation_moves_Completed_to_Cancelled_and_asks_for_a_release()
    {
        var order = await SubmittedOrderAsync();
        await _process.OnStockReservedAsync(Reserved(order), CancellationToken.None);

        await CancelAsync(order, "Changed their mind before shipping");

        StateOf(order).Status.Should().Be(FulfillmentStatus.Cancelled);
        _publisher.Published.OfType<OrderCancelledIntegrationEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task StockReserved_arriving_for_an_already_cancelled_order_asks_inventory_to_release_instead_of_throwing()
    {
        var order = await SubmittedOrderAsync();
        var message = Reserved(order);
        await CancelAsync(order, "Customer cancelled while Inventory was working");
        _publisher.Published.Clear();

        var result = await _process.OnStockReservedAsync(message, CancellationToken.None);

        result.IsSuccess.Should().BeTrue("out-of-order is normal, not an error");
        order.Status.Should().Be(OrderStatus.Cancelled);
        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<OrderCancelledIntegrationEvent>();
    }

    [Fact]
    public async Task StockReserved_for_an_order_somebody_confirmed_by_hand_just_completes_the_process()
    {
        var order = await SubmittedOrderAsync();
        order.Confirm(_clock.UtcNow).ShouldSucceedHere();

        var result = await _process.OnStockReservedAsync(Reserved(order), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        StateOf(order).Status.Should().Be(FulfillmentStatus.Completed);
    }

    [Fact]
    public async Task StockReservationFailed_for_a_process_that_is_already_decided_is_ignored()
    {
        var order = await SubmittedOrderAsync();
        var failed = Failed(order);
        await _process.OnStockReservedAsync(Reserved(order), CancellationToken.None);

        var result = await _process.OnStockReservationFailedAsync(failed, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Confirmed, "a late failure must not undo a confirmed order");
    }

    [Fact]
    public async Task Timeout_cancels_only_the_processes_that_waited_longer_than_the_limit()
    {
        var overdue = await SubmittedOrderAsync();
        _clock.Advance(Timeout - TimeSpan.FromSeconds(1));
        var recent = await SubmittedOrderAsync();
        _clock.Advance(TimeSpan.FromSeconds(1));

        var timedOut = await _process.TimeOutOverdueAsync(Timeout, maxCount: 10, CancellationToken.None);

        timedOut.Should().Be(1);
        overdue.Status.Should().Be(OrderStatus.Cancelled);
        overdue.CancellationReason!.Text.Should().Contain("timed out");
        StateOf(overdue).Status.Should().Be(FulfillmentStatus.TimedOut);
        recent.Status.Should().Be(OrderStatus.Submitted);
        StateOf(recent).Status.Should().Be(FulfillmentStatus.AwaitingReservation);
    }

    [Fact]
    public async Task Timeout_does_not_fire_exactly_before_the_limit()
    {
        var order = await SubmittedOrderAsync();
        _clock.Advance(Timeout - TimeSpan.FromTicks(1));

        var timedOut = await _process.TimeOutOverdueAsync(Timeout, 10, CancellationToken.None);

        timedOut.Should().Be(0);
        order.Status.Should().Be(OrderStatus.Submitted);
    }

    [Fact]
    public async Task A_reservation_that_arrives_after_the_timeout_is_released()
    {
        var order = await SubmittedOrderAsync();
        var message = Reserved(order);
        _clock.Advance(Timeout);
        await _process.TimeOutOverdueAsync(Timeout, 10, CancellationToken.None);
        _publisher.Published.Clear();

        await _process.OnStockReservedAsync(message, CancellationToken.None);

        order.Status.Should().Be(OrderStatus.Cancelled);
        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<OrderCancelledIntegrationEvent>();
    }

    private sealed class MovableClock : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = FixedClock.DefaultNow;

        public void Advance(TimeSpan by) => UtcNow += by;
    }
}
