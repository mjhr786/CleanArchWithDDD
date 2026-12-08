using Ordering.Domain.Orders;

namespace Ordering.Application.Fulfillment;

/// <summary>PORT: where <see cref="OrderFulfillmentState"/> is stored. Returns the state objects, never a queryable.</summary>
public interface IOrderFulfillmentStates
{
    Task<OrderFulfillmentState?> GetAsync(OrderId orderId, CancellationToken cancellationToken);

    void Add(OrderFulfillmentState state);

    /// <summary>States still waiting for an answer that started at or before <paramref name="startedAtOrBefore"/>, oldest first.</summary>
    Task<IReadOnlyList<OrderFulfillmentState>> ListAwaitingStartedAtOrBeforeAsync(
        DateTimeOffset startedAtOrBefore,
        int maxCount,
        CancellationToken cancellationToken);
}
