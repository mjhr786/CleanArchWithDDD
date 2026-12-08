using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure;

/// <summary>Adapter for <see cref="IOrderLimitsProvider"/>: the maximum order total is configuration ("Ordering:MaxOrderTotal"), not a constant in the Domain.</summary>
public sealed class OrderLimitsProvider(decimal maxOrderTotal) : IOrderLimitsProvider
{
    public const decimal DefaultMaxOrderTotal = 10_000m;

    public OrderLimits Current { get; } = OrderLimits.Of(maxOrderTotal);
}
