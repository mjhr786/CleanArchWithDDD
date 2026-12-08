using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Services;

public class OrderPricingPolicyTests
{
    private readonly OrderPricingPolicy _policy = new();

    [Theory]
    [InlineData(LoyaltyTier.Standard, 100, 0, 100)]
    [InlineData(LoyaltyTier.Silver, 100, 5, 95)]
    [InlineData(LoyaltyTier.Gold, 100, 10, 90)]
    public void loyal_customers_get_a_discount_on_the_order_total(LoyaltyTier tier, decimal subtotal, decimal discount, decimal payable)
    {
        var customer = CustomerWith(tier);
        var order = AnOrder().ForCustomer(customer.Id).WithLine(price: subtotal).Build();

        var quote = _policy.Quote(order, customer).ShouldSucceed();

        quote.Subtotal.Should().Be(Usd(subtotal));
        quote.Discount.Should().Be(Usd(discount));
        quote.Payable.Should().Be(Usd(payable));
    }

    [Fact]
    public void quoting_does_not_change_the_order_total()
    {
        var customer = CustomerWith(LoyaltyTier.Gold);
        var order = AnOrder().ForCustomer(customer.Id).WithLine(price: 50m).Build();

        _policy.Quote(order, customer).ShouldSucceed();

        order.Total.Should().Be(Usd(50m), "the discount is a policy on top; the order's total stays the sum of its lines");
        order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void an_order_without_lines_cannot_be_quoted()
    {
        var customer = CustomerWith(LoyaltyTier.Silver);
        var order = AnOrder().ForCustomer(customer.Id).Build();

        _policy.Quote(order, customer).ShouldFailWith(OrderErrors.EmptyOrder);
    }

    [Fact]
    public void quoting_an_order_for_somebody_elses_customer_is_a_programming_error()
    {
        var order = AnOrder().WithLine().Build();

        var quote = () => _policy.Quote(order, CustomerWith(LoyaltyTier.Gold));

        quote.Should().Throw<ArgumentException>();
    }

    private static Customer CustomerWith(LoyaltyTier tier)
    {
        var customer = Customer.Register(CustomerId.New(), "Ada Example").ShouldSucceed();
        customer.ChangeTier(tier);
        return customer;
    }
}
