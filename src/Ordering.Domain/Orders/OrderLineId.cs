namespace Ordering.Domain.Orders;

/// <summary>
/// Strongly typed identity of a line inside one Order (unique only within that order).
/// A readonly record struct: value equality for free, no allocation, and the compiler stops us
/// passing a CustomerId where an OrderId is expected (both are "just a Guid" otherwise).
/// <c>default(OrderLineId)</c> is an empty Guid; the aggregate rejects it where it matters.
/// </summary>
public readonly record struct OrderLineId(Guid Value)
{
    public static OrderLineId New() => new(Guid.NewGuid());

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString();
}
