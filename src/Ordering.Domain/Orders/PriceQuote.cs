using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders;

/// <summary>What the customer would pay: the order's total, the loyalty discount, and the amount payable.</summary>
public sealed record PriceQuote(Money Subtotal, Money Discount, Money Payable);
