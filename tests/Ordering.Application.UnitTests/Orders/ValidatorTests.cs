using Ordering.Application.Orders.Commands;
using Ordering.Application.Orders.Queries;
using Ordering.Application.Validation;

namespace Ordering.Application.UnitTests.Orders;

/// <summary>
/// Level 1 validation: SHAPE only. Equally important is what these validators do NOT reject: quantity 0, a blank cancellation
/// reason, a bad country code. Those are business rules; the domain answers them (see the handler and Domain tests).
/// </summary>
public class ValidatorTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public void Empty_ids_are_rejected_and_every_problem_is_reported_not_just_the_first()
    {
        var failures = new AddOrderLineCommandValidator().Validate(new AddOrderLineCommand(Guid.Empty, Guid.Empty, 1));

        failures.Select(failure => failure.PropertyName).Should().BeEquivalentTo(nameof(AddOrderLineCommand.OrderId), nameof(AddOrderLineCommand.ProductId));
    }

    [Fact]
    public void A_well_formed_command_has_no_failures()
    {
        new AddOrderLineCommandValidator().Validate(new AddOrderLineCommand(Id, Id, 1)).Should().BeEmpty();
    }

    [Fact]
    public void Business_rule_violations_are_not_the_validators_job()
    {
        new AddOrderLineCommandValidator().Validate(new AddOrderLineCommand(Id, Id, 0)).Should().BeEmpty("quantity > 0 is INV-ORD-02, owned by the domain");
        new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Id, null)).Should().BeEmpty("a reason being required is INV-ORD-07");
        new SetOrderShippingAddressCommandValidator()
            .Validate(new SetOrderShippingAddressCommand(Id, "", "", null, "", "", "NOPE"))
            .Should().BeEmpty("address content rules belong to the ShippingAddress value object");
    }

    [Fact]
    public void Absurdly_large_text_is_rejected_as_a_payload_guard()
    {
        var failures = new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Id, new string('x', 1001)));

        failures.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(CancelOrderCommand.Reason));
    }

    [Theory]
    [InlineData(0, 20, "Page")]
    [InlineData(-3, 20, "Page")]
    [InlineData(1, 0, "PageSize")]
    [InlineData(1, 101, "PageSize")]
    public void Paging_values_must_be_in_range(int page, int pageSize, string expectedProperty)
    {
        var failures = new ListOrdersForCustomerQueryValidator().Validate(new ListOrdersForCustomerQuery(Id, page, pageSize));

        failures.Should().ContainSingle().Which.PropertyName.Should().Be(expectedProperty);
    }

    [Fact]
    public void Default_paging_is_valid()
    {
        new ListOrdersForCustomerQueryValidator().Validate(new ListOrdersForCustomerQuery(Id)).Should().BeEmpty();
    }

    [Fact]
    public void Every_command_with_an_order_id_rejects_an_empty_one()
    {
        var failures = new List<IReadOnlyList<ValidationFailure>>
        {
            new CreateDraftOrderCommandValidator().Validate(new CreateDraftOrderCommand(Guid.Empty)),
            new ChangeOrderLineQuantityCommandValidator().Validate(new ChangeOrderLineQuantityCommand(Guid.Empty, Id, 1)),
            new RemoveOrderLineCommandValidator().Validate(new RemoveOrderLineCommand(Guid.Empty, Id)),
            new SubmitOrderCommandValidator().Validate(new SubmitOrderCommand(Guid.Empty)),
            new ConfirmOrderCommandValidator().Validate(new ConfirmOrderCommand(Guid.Empty)),
            new ShipOrderCommandValidator().Validate(new ShipOrderCommand(Guid.Empty)),
            new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Guid.Empty, "x")),
            new SetOrderShippingAddressCommandValidator().Validate(new SetOrderShippingAddressCommand(Guid.Empty, "a", "b", null, "c", "d", "GB")),
            new GetOrderByIdQueryValidator().Validate(new GetOrderByIdQuery(Guid.Empty)),
        };

        failures.Should().OnlyContain(list => list.Count == 1);
    }
}
