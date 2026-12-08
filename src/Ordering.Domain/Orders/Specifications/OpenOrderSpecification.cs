using System.Linq.Expressions;
using Ordering.Domain.Abstractions;

namespace Ordering.Domain.Orders.Specifications;

/// <summary>
/// "An order is open while it can still change: it is neither Shipped nor Cancelled."
/// The same rule exists as <c>OrderStateMachine.IsTerminal</c>; a test keeps the two in step
/// (an expression tree cannot call that method, because a database would not understand it).
/// </summary>
public sealed class OpenOrderSpecification : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() =>
        order => order.Status != OrderStatus.Shipped && order.Status != OrderStatus.Cancelled;
}
