namespace Ordering.Domain.Orders;

/// <summary>
/// Strongly typed identity of a product in the Catalog context. Ordering holds only this ID plus a snapshot, never a Product object.
/// A readonly record struct: value equality for free, no allocation, and the compiler stops us
/// passing a CustomerId where an OrderId is expected (both are "just a Guid" otherwise).
/// <c>default(ProductId)</c> is an empty Guid; the aggregate rejects it where it matters.
/// </summary>
public readonly record struct ProductId(Guid Value)
{
    public static ProductId New() => new(Guid.NewGuid());

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString();
}
