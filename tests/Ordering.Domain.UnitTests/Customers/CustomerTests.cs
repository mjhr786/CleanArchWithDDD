using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;

namespace Ordering.Domain.UnitTests.Customers;

public class CustomerTests
{
    [Fact]
    public void a_registered_customer_starts_on_the_standard_tier()
    {
        var customer = Customer.Register(CustomerId.New(), "  Ada Example ").ShouldSucceed();

        customer.DisplayName.Should().Be("Ada Example");
        customer.Tier.Should().Be(LoyaltyTier.Standard);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void a_customer_needs_a_display_name(string? name)
    {
        Customer.Register(CustomerId.New(), name).ShouldFailWith(CustomerErrors.DisplayNameRequired);
    }

    [Fact]
    public void a_customer_can_be_renamed_and_promoted()
    {
        var customer = Customer.Register(CustomerId.New(), "Ada").ShouldSucceed();

        customer.Rename("Ada Lovelace-Example").ShouldSucceed();
        customer.ChangeTier(LoyaltyTier.Gold);

        customer.DisplayName.Should().Be("Ada Lovelace-Example");
        customer.Tier.Should().Be(LoyaltyTier.Gold);
    }

    [Fact]
    public void an_unknown_tier_is_a_programming_error()
    {
        var customer = Customer.Register(CustomerId.New(), "Ada").ShouldSucceed();

        var promote = () => customer.ChangeTier((LoyaltyTier)99);

        promote.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void an_order_refers_to_its_customer_by_id_only()
    {
        var customer = Customer.Register(CustomerId.New(), "Ada").ShouldSucceed();

        var order = AnOrder().ForCustomer(customer.Id).Build();

        order.CustomerId.Should().Be(customer.Id);
        typeof(Order).GetProperties().Select(property => property.PropertyType)
            .Should().NotContain(typeof(Customer), "an order holds a CustomerId, never a Customer object");
    }
}
