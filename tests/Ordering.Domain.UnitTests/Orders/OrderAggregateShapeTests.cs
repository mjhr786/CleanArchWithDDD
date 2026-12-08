using Ordering.Domain.Orders;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Orders;

/// <summary>Things only the aggregate root is allowed to do, and boundaries of the aggregate.</summary>
public class OrderAggregateShapeTests
{
    [Fact]
    public void lines_are_read_only_for_callers()
    {
        var order = AnOrder().WithLine().Build();

        order.Lines.Should().NotBeAssignableTo<List<OrderLine>>();
        var asCollection = (ICollection<OrderLine>)order.Lines;
        asCollection.IsReadOnly.Should().BeTrue("callers must not be able to add or remove lines behind the aggregate's back");
        var addBehindTheBack = () => asCollection.Add(order.Lines.First());
        addBehindTheBack.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void the_line_constructor_and_quantity_change_are_internal_so_only_the_aggregate_can_use_them()
    {
        typeof(OrderLine).GetConstructors().Should().BeEmpty("no public constructor");
        typeof(OrderLine).GetMethod("ChangeQuantity", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Should().BeNull();
    }

    [Fact]
    public void an_unknown_line_id_is_a_business_error()
    {
        var order = AnOrder().WithLine().Build();

        order.ChangeLineQuantity(OrderLineId.New(), Qty(2), GenerousLimit, Now).ShouldFailWith(OrderErrors.OrderLineNotFound);
        order.RemoveLine(OrderLineId.New(), Now).ShouldFailWith(OrderErrors.OrderLineNotFound);
    }

    [Fact]
    public void programming_errors_throw_instead_of_returning_a_result()
    {
        var order = AnOrder().Build();

        var nullSku = () => order.AddLine(ProductId.New(), null!, "Mug", Usd(5m), Qty(1), GenerousLimit, Now);
        var blankName = () => order.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), " ", Usd(5m), Qty(1), GenerousLimit, Now);
        var emptyProduct = () => order.AddLine(default, SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now);

        nullSku.Should().Throw<ArgumentNullException>();
        blankName.Should().Throw<ArgumentException>();
        emptyProduct.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void two_orders_are_equal_when_they_have_the_same_identity()
    {
        var customer = Ordering.Domain.Customers.CustomerId.New();
        var id = OrderId.New();
        var first = Order.StartDraft(id, customer, Now);
        var second = Order.StartDraft(id, customer, Now);
        second.AddLine(ProductId.New(), SkuOf("MUG-WHITE"), "Mug", Usd(5m), Qty(1), GenerousLimit, Now).ShouldSucceed();

        first.Should().Be(second, "an entity is its identity, not its current values");
    }
}
