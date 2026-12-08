namespace Ordering.Domain.Orders;

/// <summary>
/// Strongly typed identity of the Order aggregate.
/// A readonly record struct: value equality for free, no allocation, and the compiler stops us
/// passing a CustomerId where an OrderId is expected (both are "just a Guid" otherwise).
/// <c>default(OrderId)</c> is an empty Guid; the aggregate rejects it where it matters.
/// </summary>
public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString();
}
