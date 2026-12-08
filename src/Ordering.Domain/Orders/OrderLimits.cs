using Ordering.Domain.Abstractions;

namespace Ordering.Domain.Orders;

/// <summary>
/// The business limits an order must respect (INV-ORD-04). The RULE lives in <see cref="Order"/>; the VALUE is
/// configuration, supplied by the Application layer on every call, because the Domain never reads configuration
/// and the limit may be lowered after lines were added. See docs/08-decision-records/adr-0004-outside-values-enter-as-arguments.md.
/// Simplification: one number, read as "in the order's currency". A real system would hold a limit per currency.
/// </summary>
public sealed class OrderLimits : ValueObject
{
    private OrderLimits(decimal maxTotal)
    {
        MaxTotal = maxTotal;
    }

    public decimal MaxTotal { get; }

    /// <summary>A non-positive limit is a configuration bug, not user input, so it throws.</summary>
    public static OrderLimits Of(decimal maxTotal)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTotal);
        return new OrderLimits(maxTotal);
    }

    public bool IsExceededBy(decimal total) => total > MaxTotal;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return MaxTotal;
    }
}
