using Ordering.Domain.Orders;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. An adapter that leaks a query the caller can keep composing.</summary>
public sealed class BadQueryableAdapter
{
    public IQueryable<Order> Orders() => throw new NotSupportedException();

    public Task<IQueryable<Order>> OrdersAsync() => throw new NotSupportedException();

    public IQueryable<Order> AllOrders => throw new NotSupportedException();
}

/// <summary>The right shape: results, never queries.</summary>
public sealed class GoodResultAdapter
{
    public Task<Order?> GetByIdAsync(OrderId id) => throw new NotSupportedException();

    public Task<IReadOnlyList<Order>> ListAsync() => throw new NotSupportedException();
}
