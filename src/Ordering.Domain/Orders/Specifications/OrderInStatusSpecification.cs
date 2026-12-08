using System.Linq.Expressions;
using Ordering.Domain.Abstractions;

namespace Ordering.Domain.Orders.Specifications;

/// <summary>"The order is in this exact status" (for example the warehouse's list of Confirmed orders).</summary>
public sealed class OrderInStatusSpecification(OrderStatus status) : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() =>
        order => order.Status == status;
}
