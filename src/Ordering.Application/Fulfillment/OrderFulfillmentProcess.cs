using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.Results;
using Shared.Contracts.Inventory;
using Shared.Contracts.Ordering;

namespace Ordering.Application.Fulfillment;

/// <summary>
/// THE PROCESS MANAGER (orchestrated saga) for "submit an order, get stock reserved, confirm or cancel".
/// <para>
/// The whole conversation with Inventory is in THIS class, in one place, so the story can be read top to bottom instead of being
/// reconstructed from scattered event handlers (docs/07-integration/saga-and-eventual-consistency.md explains orchestration vs
/// choreography and why we chose this). It owns a persisted state (<see cref="OrderFulfillmentState"/>) and reacts to five things:
/// </para>
/// <list type="number">
/// <item><see cref="StartAsync"/>: the order was submitted. Remember it and ask Inventory to reserve.</item>
/// <item><see cref="OnStockReservedAsync"/>: Inventory reserved. Confirm the order (or, if the world moved on, give the stock back).</item>
/// <item><see cref="OnStockReservationFailedAsync"/>: Inventory could not. Cancel the order (compensation inside Ordering).</item>
/// <item><see cref="OnOrderCancelledAsync"/>: the order got cancelled, by anyone. Tell Inventory to release.</item>
/// <item><see cref="TimeOutOverdueAsync"/>: no answer in time. Cancel the order.</item>
/// </list>
/// <para>
/// <b>Rules every method follows:</b> it never decides a BUSINESS rule (the Order aggregate does: it is the one that refuses
/// to confirm a cancelled order); it only decides the NEXT STEP of the conversation. It never throws for a message that
/// arrives late, twice or out of order: the state says "not applicable" and the method does the safe thing (usually: ask Inventory
/// to release). It never saves: the unit of work commits the order, the state and the outbox rows in one transaction.
/// </para>
/// </summary>
public sealed class OrderFulfillmentProcess(
    IOrderFulfillmentStates states,
    IOrderRepository orders,
    IIntegrationEventPublisher publisher,
    IClock clock)
{
    /// <summary>Step 1. Called from the OrderSubmitted domain-event handler, inside the Submit command's transaction.</summary>
    public async Task StartAsync(OrderSubmitted submitted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(submitted);

        var state = OrderFulfillmentState.Start(submitted.OrderId, Guid.NewGuid(), submitted.OccurredAt);
        states.Add(state);

        await publisher.PublishAsync(
            new OrderSubmittedIntegrationEvent(
                EventId: Guid.NewGuid(),
                CorrelationId: state.CorrelationId,
                OccurredOn: submitted.OccurredAt,
                OrderId: submitted.OrderId.Value,
                Lines: submitted.Lines.Select(line => new OrderedLine(line.Sku.Value, line.Quantity.Value)).ToList()),
            cancellationToken);
    }

    /// <summary>
    /// Step 4. Called from the OrderCancelled domain-event handler for EVERY cancellation. The state moves to Cancelled only if
    /// it was still open (a Failed or TimedOut process keeps its more specific status), and Inventory is always told, because
    /// its release is idempotent and "tell always" is simpler than "work out whether anything was reserved".
    /// </summary>
    public async Task OnOrderCancelledAsync(OrderCancelled cancelled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelled);

        var state = await states.GetAsync(cancelled.OrderId, cancellationToken);
        state?.MarkCancelled(clock.UtcNow);

        await PublishCancelledAsync(cancelled.OrderId, state?.CorrelationId ?? Guid.NewGuid(), cancelled.Reason, cancelled.OccurredAt, cancellationToken);
    }

    /// <summary>Step 2. Inventory reserved every line.</summary>
    public async Task<Result> OnStockReservedAsync(StockReservedIntegrationEvent message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var orderId = new OrderId(message.OrderId);
        var state = await states.GetAsync(orderId, cancellationToken);

        if (state is null || !state.IsAwaitingReservation)
        {
            // Duplicate (already Completed), or LATE: the order was cancelled / failed / timed out while Inventory was working.
            // The reservation now holds stock for an order that will never ship: give it back.
            if (state is null || state.Status != FulfillmentStatus.Completed)
            {
                await PublishCancelledAsync(orderId, message.CorrelationId, "Stock reserved for an order that is no longer open.", clock.UtcNow, cancellationToken);
            }

            return Result.Success();
        }

        var order = await orders.GetByIdAsync(orderId, cancellationToken);
        switch (order?.Status)
        {
            case OrderStatus.Submitted:
                var confirmed = order.Confirm(clock.UtcNow);
                if (confirmed.IsFailure)
                {
                    return confirmed;
                }

                state.MarkCompleted(clock.UtcNow);
                return Result.Success();

            case OrderStatus.Confirmed or OrderStatus.Shipped:
                // Somebody confirmed it by hand first. Nothing to change in the order; the reservation is exactly what it needs.
                state.MarkCompleted(clock.UtcNow);
                return Result.Success();

            default:
                // Order missing, still a draft, or cancelled: the reservation is useless, release it.
                state.MarkCancelled(clock.UtcNow);
                await PublishCancelledAsync(orderId, state.CorrelationId, "Stock reserved for an order that is no longer open.", clock.UtcNow, cancellationToken);
                return Result.Success();
        }
    }

    /// <summary>Step 3. Inventory could not reserve (nothing is reserved: its reservation is all-or-nothing).</summary>
    public async Task<Result> OnStockReservationFailedAsync(StockReservationFailedIntegrationEvent message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var orderId = new OrderId(message.OrderId);
        var state = await states.GetAsync(orderId, cancellationToken);
        if (state is null || !state.IsAwaitingReservation)
        {
            return Result.Success(); // duplicate or late: the outcome was already decided
        }

        var reason = message.Sku is null
            ? $"Stock reservation failed: {message.Reason}."
            : $"Stock reservation failed: {message.Reason} ({message.Sku}).";

        return await CancelOrderAsync(orderId, state, reason, state.MarkFailed, cancellationToken);
    }

    /// <summary>
    /// Step 5. Cancels every process that has waited longer than the configured timeout. Time comes from <see cref="IClock"/>,
    /// so tests move the clock instead of waiting. Returns how many orders were timed out.
    /// <para>
    /// <b>Why cancel and not "needs attention":</b> Order has no such status, and inventing one would put a saga concern into
    /// the domain. Cancelling is safe because a late reservation is released again (<see cref="OnStockReservedAsync"/>).
    /// A real system would also notify somebody.
    /// </para>
    /// </summary>
    public async Task<int> TimeOutOverdueAsync(TimeSpan timeout, int maxCount, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var overdue = await states.ListAwaitingStartedAtOrBeforeAsync(now - timeout, maxCount, cancellationToken);

        var timedOut = 0;
        foreach (var state in overdue)
        {
            var result = await CancelOrderAsync(
                state.Id,
                state,
                $"Stock reservation timed out after {timeout.TotalSeconds:F0} seconds.",
                state.MarkTimedOut,
                cancellationToken);

            if (result.IsSuccess)
            {
                timedOut++;
            }
        }

        return timedOut;
    }

    /// <summary>Cancel the order for a process-level reason, and move the state to its specific end status FIRST (see OnOrderCancelledAsync).</summary>
    private async Task<Result> CancelOrderAsync(
        OrderId orderId,
        OrderFulfillmentState state,
        string reason,
        Func<DateTimeOffset, bool> markState,
        CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(orderId, cancellationToken);
        var now = clock.UtcNow;

        if (order is null || order.Status != OrderStatus.Submitted)
        {
            // Already confirmed by hand, shipped, or cancelled by somebody else: not ours to cancel.
            if (order?.Status is OrderStatus.Confirmed or OrderStatus.Shipped)
            {
                state.MarkCompleted(now);
            }
            else
            {
                state.MarkCancelled(now);
            }

            return Result.Success();
        }

        markState(now);
        return order.Cancel(reason, now);
    }

    private Task PublishCancelledAsync(OrderId orderId, Guid correlationId, string reason, DateTimeOffset occurredOn, CancellationToken cancellationToken) =>
        publisher.PublishAsync(
            new OrderCancelledIntegrationEvent(Guid.NewGuid(), correlationId, occurredOn, orderId.Value, reason),
            cancellationToken);
}
