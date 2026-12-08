using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Specifications;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Specifications;

public class SpecificationTests
{
    [Theory]
    [InlineData(OrderStatus.Draft, true)]
    [InlineData(OrderStatus.Submitted, true)]
    [InlineData(OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void an_order_is_open_until_it_ships_or_is_cancelled(OrderStatus status, bool expectedOpen)
    {
        var order = AnOrder().InStatus(status).Build();

        new OpenOrderSpecification().IsSatisfiedBy(order).Should().Be(expectedOpen);
    }

    [Theory]
    [InlineData(OrderStatus.Draft)]
    [InlineData(OrderStatus.Submitted)]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled)]
    public void the_open_rule_agrees_with_the_state_machine_an_open_order_is_exactly_one_that_can_still_be_cancelled(OrderStatus status)
    {
        var forSpecification = AnOrder().InStatus(status).Build();
        var forCancel = AnOrder().InStatus(status).Build();

        var canStillBeCancelled = forCancel.Cancel("Check", Now).IsSuccess;

        new OpenOrderSpecification().IsSatisfiedBy(forSpecification).Should().Be(canStillBeCancelled);
    }

    [Fact]
    public void orders_are_matched_by_customer()
    {
        var ada = CustomerId.New();
        var adasOrder = AnOrder().ForCustomer(ada).Build();
        var otherOrder = AnOrder().Build();
        var spec = new OrderPlacedByCustomerSpecification(ada);

        spec.IsSatisfiedBy(adasOrder).Should().BeTrue();
        spec.IsSatisfiedBy(otherOrder).Should().BeFalse();
    }

    [Fact]
    public void specifications_combine_with_and()
    {
        var ada = CustomerId.New();
        var openForAda = new OpenOrderSpecification().And(new OrderPlacedByCustomerSpecification(ada));

        openForAda.IsSatisfiedBy(AnOrder().ForCustomer(ada).Build()).Should().BeTrue("open and Ada's");
        openForAda.IsSatisfiedBy(AnOrder().ForCustomer(ada).InStatus(OrderStatus.Shipped).Build()).Should().BeFalse("Ada's but shipped");
        openForAda.IsSatisfiedBy(AnOrder().Build()).Should().BeFalse("open but not Ada's");
    }

    [Fact]
    public void specifications_combine_with_or_and_not()
    {
        var shippedOrCancelled = new OrderInStatusSpecification(OrderStatus.Shipped).Or(new OrderInStatusSpecification(OrderStatus.Cancelled));
        var notShippedOrCancelled = shippedOrCancelled.Not();

        shippedOrCancelled.IsSatisfiedBy(AnOrder().InStatus(OrderStatus.Cancelled).Build()).Should().BeTrue();
        shippedOrCancelled.IsSatisfiedBy(AnOrder().Build()).Should().BeFalse();
        notShippedOrCancelled.IsSatisfiedBy(AnOrder().Build()).Should().BeTrue();
    }

    [Fact]
    public void a_specification_is_also_an_expression_a_repository_can_translate_to_a_query()
    {
        var orders = new[]
        {
            AnOrder().Build(),
            AnOrder().InStatus(OrderStatus.Shipped).Build(),
        };

        var open = orders.AsQueryable().Where(new OpenOrderSpecification().ToExpression()).ToList();

        open.Should().ContainSingle().Which.Status.Should().Be(OrderStatus.Draft);
    }
}
