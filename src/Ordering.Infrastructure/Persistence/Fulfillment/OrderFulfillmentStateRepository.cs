using Microsoft.EntityFrameworkCore;
using Ordering.Application.Fulfillment;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.Persistence.Fulfillment;

/// <summary>Adapter for <see cref="IOrderFulfillmentStates"/>. Like every repository: returns state objects, never IQueryable, never saves.</summary>
public sealed class OrderFulfillmentStateRepository(OrderingDbContext dbContext) : IOrderFulfillmentStates
{
    // FindAsync looks at what this scope already tracks BEFORE it queries, so a state added earlier in the same request is found.
    public async Task<OrderFulfillmentState?> GetAsync(OrderId orderId, CancellationToken cancellationToken) =>
        await dbContext.FulfillmentStates.FindAsync([orderId], cancellationToken);

    public void Add(OrderFulfillmentState state) => dbContext.FulfillmentStates.Add(state);

    public async Task<IReadOnlyList<OrderFulfillmentState>> ListAwaitingStartedAtOrBeforeAsync(
        DateTimeOffset startedAtOrBefore,
        int maxCount,
        CancellationToken cancellationToken) =>
        await dbContext.FulfillmentStates
            .Where(state => state.Status == FulfillmentStatus.AwaitingReservation && state.StartedOn <= startedAtOrBefore)
            .OrderBy(state => state.StartedOn)
            .ThenBy(state => state.Id)
            .Take(maxCount)
            .ToListAsync(cancellationToken);
}
