using System.Linq.Expressions;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;

namespace Ordering.Domain.Orders.Specifications;

/// <summary>"The order belongs to this customer."</summary>
public sealed class OrderPlacedByCustomerSpecification(CustomerId customerId) : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() =>
        order => order.CustomerId == customerId;
}
