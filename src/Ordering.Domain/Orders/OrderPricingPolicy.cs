using Ordering.Domain.Customers;
using Ordering.Domain.Results;

namespace Ordering.Domain.Orders;

/// <summary>
/// DOMAIN SERVICE: pricing needs facts from TWO aggregates (the order's total and the customer's loyalty tier),
/// and neither owns the other, so the logic belongs to neither. It is stateless, holds no data, and changes nothing:
/// it only computes a <see cref="PriceQuote"/>. <see cref="Order.Total"/> stays the plain sum of the lines (INV-ORD-11);
/// the discount is a policy applied on top, not part of the order's consistency rules.
/// See docs/03-domain-layer/domain-services-and-specifications.md.
/// </summary>
public sealed class OrderPricingPolicy
{
    public Result<PriceQuote> Quote(Order order, Customer customer)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(customer);
        if (order.CustomerId != customer.Id)
        {
            throw new ArgumentException("The customer is not the owner of this order.", nameof(customer));
        }

        if (order.Total is not { } subtotal)
        {
            return Result.Failure<PriceQuote>(OrderErrors.EmptyOrder);
        }

        var discount = subtotal.Multiply(DiscountRate(customer.Tier));
        return Result.Success(new PriceQuote(subtotal, discount, subtotal.Subtract(discount)));
    }

    /// <summary>The discount rate for a tier. A real system would load this from a price list.</summary>
    public static decimal DiscountRate(LoyaltyTier tier) => tier switch
    {
        LoyaltyTier.Standard => 0m,
        LoyaltyTier.Silver => 0.05m,
        LoyaltyTier.Gold => 0.10m,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown loyalty tier."),
    };
}
