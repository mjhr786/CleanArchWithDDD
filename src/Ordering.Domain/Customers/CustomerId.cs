namespace Ordering.Domain.Customers;

/// <summary>
/// Strongly typed identity of a Customer. <see cref="Orders.Order"/> stores this and nothing else about the customer.
/// </summary>
public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.NewGuid());

    public bool IsEmpty => Value == Guid.Empty;

    public override string ToString() => Value.ToString();
}
