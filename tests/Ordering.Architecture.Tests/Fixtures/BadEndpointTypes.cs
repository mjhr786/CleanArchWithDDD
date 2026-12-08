using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Orders;

namespace Ordering.Architecture.Tests.Fixtures.Endpoints;

/// <summary>DELIBERATELY WRONG. A "fat endpoint": Domain types in its signature, and the database reached from the endpoint itself.</summary>
public static class BadFatEndpoint
{
    public static Task<Order?> Handle(OrderId id, DbContext db) => throw new NotSupportedException();

    public static void Touch(IOrderRepository repository) => throw new NotSupportedException(repository.ToString());

    public static OrderStatus LastStatus { get; set; }
}

/// <summary>The right shape: primitives, HTTP and Application-style inputs only.</summary>
public static class GoodThinEndpoint
{
    public static Task<IResultMarker> Handle(Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public interface IResultMarker;
}
