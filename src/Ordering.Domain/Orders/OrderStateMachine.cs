using Ordering.Domain.Results;

namespace Ordering.Domain.Orders;

/// <summary>
/// The whole life cycle in ONE table instead of if-statements scattered through methods
/// (INV-ORD-06, INV-ORD-07, INV-ORD-13). To change the process, edit the table and its test.
/// Mirrors the state diagram in docs/01-strategic-design/aggregates-and-invariants.md.
/// </summary>
internal static class OrderStateMachine
{
    private static readonly Dictionary<(OrderStatus From, OrderTrigger Trigger), OrderStatus> Transitions = new()
    {
        [(OrderStatus.Draft, OrderTrigger.Submit)] = OrderStatus.Submitted,
        [(OrderStatus.Submitted, OrderTrigger.Confirm)] = OrderStatus.Confirmed,
        [(OrderStatus.Confirmed, OrderTrigger.Ship)] = OrderStatus.Shipped,
        [(OrderStatus.Draft, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.Submitted, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.Confirmed, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
    };

    /// <summary>The status after <paramref name="trigger"/>, or the business error explaining why it is not allowed.</summary>
    public static Result<OrderStatus> Fire(OrderStatus current, OrderTrigger trigger)
    {
        if (Transitions.TryGetValue((current, trigger), out var next))
        {
            return Result.Success(next);
        }

        // "Too late to cancel" is a distinct business situation worth its own error.
        return current == OrderStatus.Shipped && trigger == OrderTrigger.Cancel
            ? Result.Failure<OrderStatus>(OrderErrors.OrderAlreadyShipped)
            : Result.Failure<OrderStatus>(OrderErrors.InvalidStateTransition(current, trigger));
    }

    public static bool IsTerminal(OrderStatus status) => status is OrderStatus.Shipped or OrderStatus.Cancelled;
}
