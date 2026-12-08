using Ordering.Domain.Orders;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.OrderBuilder;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.Orders;

/// <summary>
/// Every (status x action) pair, checked against the table in docs/01-strategic-design/aggregates-and-invariants.md.
/// The expectations below are written out by hand on purpose: they must NOT be derived from the production table,
/// or a mistake there would be copied here and the test would agree with the bug.
/// </summary>
public class StateMachineTests
{
    private static readonly OrderStatus[] AllStatuses = Enum.GetValues<OrderStatus>();

    private static readonly OrderTrigger[] AllTriggers = Enum.GetValues<OrderTrigger>();

    /// <summary>Allowed transitions from the doc's state table. Everything not listed must be rejected.</summary>
    private static readonly Dictionary<(OrderStatus, OrderTrigger), OrderStatus> Allowed = new()
    {
        [(OrderStatus.Draft, OrderTrigger.Submit)] = OrderStatus.Submitted,
        [(OrderStatus.Draft, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.Submitted, OrderTrigger.Confirm)] = OrderStatus.Confirmed,
        [(OrderStatus.Submitted, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
        [(OrderStatus.Confirmed, OrderTrigger.Ship)] = OrderStatus.Shipped,
        [(OrderStatus.Confirmed, OrderTrigger.Cancel)] = OrderStatus.Cancelled,
    };

    public static TheoryData<OrderStatus, OrderTrigger, OrderStatus> ValidTransitions()
    {
        var data = new TheoryData<OrderStatus, OrderTrigger, OrderStatus>();
        foreach (var ((from, trigger), to) in Allowed)
        {
            data.Add(from, trigger, to);
        }

        return data;
    }

    public static TheoryData<OrderStatus, OrderTrigger> InvalidTransitions()
    {
        var data = new TheoryData<OrderStatus, OrderTrigger>();
        foreach (var status in AllStatuses)
        {
            foreach (var trigger in AllTriggers.Where(trigger => !Allowed.ContainsKey((status, trigger))))
            {
                data.Add(status, trigger);
            }
        }

        return data;
    }

    [Fact]
    public void the_table_covers_every_status_and_action()
    {
        (Allowed.Count + InvalidTransitions().Count).Should().Be(AllStatuses.Length * AllTriggers.Length);
    }

    [Theory]
    [MemberData(nameof(ValidTransitions))]
    public void a_valid_transition_moves_the_order_to_the_next_status(OrderStatus from, OrderTrigger trigger, OrderStatus expected)
    {
        // Lines and an address are added so that Submit's own rules (INV-ORD-01, INV-ORD-10) are satisfied.
        var order = AnOrder().WithLine().WithShippingAddress().InStatus(from).Build();

        Perform(order, trigger).ShouldSucceed();

        order.Status.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(InvalidTransitions))]
    public void an_invalid_transition_is_rejected_and_changes_nothing(OrderStatus from, OrderTrigger trigger)
    {
        var order = AnOrder().InStatus(from).Build();

        var result = Perform(order, trigger);

        result.ShouldFailWith(from == OrderStatus.Shipped && trigger == OrderTrigger.Cancel
            ? "OrderAlreadyShipped"
            : "InvalidStateTransition");
        order.Status.Should().Be(from);
        order.DomainEvents.Should().BeEmpty("a rejected action must not announce anything");
    }

    [Theory]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Cancelled)]
    public void terminal_states_reject_every_action(OrderStatus terminal)
    {
        foreach (var trigger in AllTriggers)
        {
            var order = AnOrder().InStatus(terminal).Build();

            Perform(order, trigger).IsFailure.Should().BeTrue($"{terminal} is terminal, but {trigger} succeeded");
        }
    }

    private static Ordering.Domain.Results.Result Perform(Order order, OrderTrigger trigger) => trigger switch
    {
        OrderTrigger.Submit => order.Submit(GenerousLimit, Now),
        OrderTrigger.Confirm => order.Confirm(Now),
        OrderTrigger.Ship => order.Ship(Now),
        OrderTrigger.Cancel => order.Cancel("Because", Now),
        _ => throw new ArgumentOutOfRangeException(nameof(trigger)),
    };
}
