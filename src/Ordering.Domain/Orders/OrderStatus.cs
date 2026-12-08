namespace Ordering.Domain.Orders;

/// <summary>
/// Where an order is in its life. Only <see cref="OrderStateMachine"/> decides which move is legal,
/// and only <see cref="Order"/> applies it. (The strategy doc lists this under value objects; an enum is the simplest
/// form of a closed set of named values.)
/// </summary>
public enum OrderStatus
{
    Draft = 1,
    Submitted = 2,
    Confirmed = 3,
    Shipped = 4,
    Cancelled = 5,
}
