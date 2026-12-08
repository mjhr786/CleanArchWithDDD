namespace Ordering.Domain.Customers;

/// <summary>How loyal a customer is, which decides their discount in <see cref="Orders.OrderPricingPolicy"/>.</summary>
public enum LoyaltyTier
{
    Standard = 0,
    Silver = 1,
    Gold = 2,
}
