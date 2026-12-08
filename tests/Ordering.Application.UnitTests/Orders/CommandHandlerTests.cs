using Ordering.Application.Errors;
using Ordering.Application.Orders.Commands;
using Ordering.Application.UnitTests.Support;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.Results;

namespace Ordering.Application.UnitTests.Orders;

/// <summary>
/// Handlers are tested WITHOUT the pipeline: just the handler plus fakes of its ports.
/// The questions are "does it orchestrate correctly?" (load, call the domain, map the failure), not "is the business rule right?"
/// (the Domain tests own that). Notice how few cases each handler needs: it has almost no logic of its own.
/// </summary>
public class CommandHandlerTests
{
    private readonly InMemoryOrderRepository _orders = new();
    private readonly FakeCatalog _catalog = new();
    private readonly FixedClock _clock = new();
    private readonly FixedLimits _limits = new();

    // ---- CreateDraftOrder -------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateDraftOrder_adds_a_draft_for_the_customer_and_returns_its_id()
    {
        var handler = new CreateDraftOrderCommandHandler(_orders, _clock);

        var result = await handler.HandleAsync(new CreateDraftOrderCommand(Builders.Customer.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var order = _orders.All.Should().ContainSingle().Subject;
        order.Id.Value.Should().Be(result.Value);
        order.CustomerId.Should().Be(Builders.Customer);
        order.Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public async Task CreateDraftOrder_stamps_the_event_with_the_clock_not_with_ambient_time()
    {
        var handler = new CreateDraftOrderCommandHandler(_orders, _clock);

        await handler.HandleAsync(new CreateDraftOrderCommand(Builders.Customer.Value), CancellationToken.None);

        _orders.All.Single().DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<OrderDraftStarted>()
            .Which.OccurredAt.Should().Be(FixedClock.DefaultNow);
    }

    // ---- AddOrderLine -----------------------------------------------------------------------------------------

    [Fact]
    public async Task AddOrderLine_takes_name_sku_and_price_from_the_catalog_never_from_the_caller()
    {
        var product = _catalog.Add("WIDGET-1", 19.99m, "Widget");
        var order = Builders.Draft(_orders);
        var handler = new AddOrderLineCommandHandler(_orders, _catalog, _limits, _clock);

        var result = await handler.HandleAsync(new AddOrderLineCommand(order.Id.Value, product.ProductId.Value, 3), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = order.Lines.Should().ContainSingle().Subject;
        line.Id.Value.Should().Be(result.Value);
        line.Sku.Value.Should().Be("WIDGET-1");
        line.ProductName.Should().Be("Widget");
        line.UnitPrice.Amount.Should().Be(19.99m);
        line.Quantity.Value.Should().Be(3);
    }

    [Fact]
    public async Task AddOrderLine_for_a_product_the_catalog_does_not_know_fails_with_ProductNotFound_and_changes_nothing()
    {
        var order = Builders.Draft(_orders);
        var handler = new AddOrderLineCommandHandler(_orders, _catalog, _limits, _clock);

        var result = await handler.HandleAsync(new AddOrderLineCommand(order.Id.Value, Guid.NewGuid(), 1), CancellationToken.None);

        result.FailureOf().Should().Be(ApplicationErrors.ProductNotFound);
        order.Lines.Should().BeEmpty();
        order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task AddOrderLine_with_quantity_zero_is_rejected_by_the_domain_value_object_not_by_the_handler()
    {
        var product = _catalog.Add("WIDGET-1", 10m);
        var order = Builders.Draft(_orders);
        var handler = new AddOrderLineCommandHandler(_orders, _catalog, _limits, _clock);

        var result = await handler.HandleAsync(new AddOrderLineCommand(order.Id.Value, product.ProductId.Value, 0), CancellationToken.None);

        result.FailureOf().Code.Should().Be("InvalidQuantity");
    }

    [Fact]
    public async Task AddOrderLine_passes_domain_rule_failures_through_unchanged()
    {
        var product = _catalog.Add("WIDGET-1", 10m);
        var order = Builders.Draft(_orders);
        var handler = new AddOrderLineCommandHandler(_orders, _catalog, _limits, _clock);
        var command = new AddOrderLineCommand(order.Id.Value, product.ProductId.Value, 1);

        (await handler.HandleAsync(command, CancellationToken.None)).IsSuccess.Should().BeTrue();
        var second = await handler.HandleAsync(command, CancellationToken.None);

        second.FailureOf().Should().Be(OrderErrors.DuplicateSku);
    }

    [Fact]
    public async Task AddOrderLine_hands_the_configured_limit_to_the_aggregate()
    {
        var product = _catalog.Add("WIDGET-1", 100m);
        var order = Builders.Draft(_orders);
        var handler = new AddOrderLineCommandHandler(_orders, _catalog, new FixedLimits(250m), _clock);

        var result = await handler.HandleAsync(new AddOrderLineCommand(order.Id.Value, product.ProductId.Value, 3), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.OrderLimitExceeded);
    }

    // ---- ChangeOrderLineQuantity / RemoveOrderLine ------------------------------------------------------------

    [Fact]
    public async Task ChangeOrderLineQuantity_updates_the_line()
    {
        var order = Builders.Draft(_orders);
        var lineId = Builders.AddLine(order, _catalog.Add("SKU-A", 10m));
        var handler = new ChangeOrderLineQuantityCommandHandler(_orders, _limits, _clock);

        var result = await handler.HandleAsync(new ChangeOrderLineQuantityCommand(order.Id.Value, lineId.Value, 7), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Lines.Single().Quantity.Value.Should().Be(7);
    }

    [Fact]
    public async Task ChangeOrderLineQuantity_on_an_unknown_line_returns_the_domain_error()
    {
        var order = Builders.Draft(_orders);
        var handler = new ChangeOrderLineQuantityCommandHandler(_orders, _limits, _clock);

        var result = await handler.HandleAsync(new ChangeOrderLineQuantityCommand(order.Id.Value, Guid.NewGuid(), 2), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.OrderLineNotFound);
    }

    [Fact]
    public async Task RemoveOrderLine_removes_the_line()
    {
        var order = Builders.Draft(_orders);
        var lineId = Builders.AddLine(order, _catalog.Add("SKU-A", 10m));
        var handler = new RemoveOrderLineCommandHandler(_orders, _clock);

        var result = await handler.HandleAsync(new RemoveOrderLineCommand(order.Id.Value, lineId.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Lines.Should().BeEmpty();
    }

    // ---- SetOrderShippingAddress ------------------------------------------------------------------------------

    [Fact]
    public async Task SetOrderShippingAddress_maps_the_primitives_to_a_value_object_and_sets_it()
    {
        var order = Builders.Draft(_orders);
        var handler = new SetOrderShippingAddressCommandHandler(_orders, _clock);

        var result = await handler.HandleAsync(
            new SetOrderShippingAddressCommand(order.Id.Value, "Ada Lovelace", "1 Analytical St", null, "London", "N1 9GU", "gb"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.ShippingAddress!.CountryCode.Should().Be("GB", "the value object normalised it");
    }

    [Fact]
    public async Task SetOrderShippingAddress_with_an_invalid_address_returns_the_value_objects_error()
    {
        var order = Builders.Draft(_orders);
        var handler = new SetOrderShippingAddressCommandHandler(_orders, _clock);

        var result = await handler.HandleAsync(
            new SetOrderShippingAddressCommand(order.Id.Value, "Ada", "1 Analytical St", null, "London", "N1 9GU", "GBR"),
            CancellationToken.None);

        result.FailureOf().Code.Should().Be("InvalidShippingAddress");
        order.ShippingAddress.Should().BeNull();
    }

    // ---- Submit / Confirm / Ship / Cancel ---------------------------------------------------------------------

    [Fact]
    public async Task SubmitOrder_moves_a_ready_order_to_Submitted_and_records_the_event()
    {
        var order = Builders.ReadyToSubmit(_orders, _catalog);
        var handler = new SubmitOrderCommandHandler(_orders, _limits, _clock);

        var result = await handler.HandleAsync(new SubmitOrderCommand(order.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Submitted);
        order.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<OrderSubmitted>();
    }

    [Fact]
    public async Task SubmitOrder_on_an_empty_draft_returns_EmptyOrder_and_raises_no_event()
    {
        var order = Builders.Draft(_orders);
        var handler = new SubmitOrderCommandHandler(_orders, _limits, _clock);

        var result = await handler.HandleAsync(new SubmitOrderCommand(order.Id.Value), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.EmptyOrder);
        order.Status.Should().Be(OrderStatus.Draft);
        order.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task ConfirmOrder_and_ShipOrder_walk_the_order_forward()
    {
        var order = Builders.ReadyToSubmit(_orders, _catalog);
        order.Submit(_limits.Current, FixedClock.DefaultNow).ShouldSucceedHere();

        (await new ConfirmOrderCommandHandler(_orders, _clock).HandleAsync(new ConfirmOrderCommand(order.Id.Value), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Confirmed);

        (await new ShipOrderCommandHandler(_orders, _clock).HandleAsync(new ShipOrderCommand(order.Id.Value), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Shipped);
    }

    [Fact]
    public async Task ShipOrder_on_a_draft_returns_InvalidStateTransition()
    {
        var order = Builders.Draft(_orders);

        var result = await new ShipOrderCommandHandler(_orders, _clock).HandleAsync(new ShipOrderCommand(order.Id.Value), CancellationToken.None);

        result.FailureOf().Code.Should().Be("InvalidStateTransition");
    }

    [Fact]
    public async Task CancelOrder_with_a_reason_cancels_the_order()
    {
        var order = Builders.Draft(_orders);

        var result = await new CancelOrderCommandHandler(_orders, _clock)
            .HandleAsync(new CancelOrderCommand(order.Id.Value, "Changed my mind"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancellationReason!.Text.Should().Be("Changed my mind");
    }

    [Fact]
    public async Task CancelOrder_without_a_reason_is_rejected_by_the_domain()
    {
        var order = Builders.Draft(_orders);

        var result = await new CancelOrderCommandHandler(_orders, _clock)
            .HandleAsync(new CancelOrderCommand(order.Id.Value, "   "), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.CancellationReasonRequired);
        order.Status.Should().Be(OrderStatus.Draft);
    }

    [Fact]
    public async Task CancelOrder_on_a_shipped_order_returns_OrderAlreadyShipped()
    {
        var order = Builders.ReadyToSubmit(_orders, _catalog);
        order.Submit(_limits.Current, FixedClock.DefaultNow).ShouldSucceedHere();
        order.Confirm(FixedClock.DefaultNow).ShouldSucceedHere();
        order.Ship(FixedClock.DefaultNow).ShouldSucceedHere();

        var result = await new CancelOrderCommandHandler(_orders, _clock)
            .HandleAsync(new CancelOrderCommand(order.Id.Value, "too late"), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.OrderAlreadyShipped);
    }

    // ---- Shared behaviour: the order must exist --------------------------------------------------------------

    [Fact]
    public async Task Every_command_on_an_unknown_order_fails_with_OrderNotFound()
    {
        var unknown = Guid.NewGuid();
        var product = _catalog.Add("SKU-A", 10m);

        var outcomes = new Dictionary<string, Task<Error>>
        {
            ["AddOrderLine"] = Failure(new AddOrderLineCommandHandler(_orders, _catalog, _limits, _clock)
                .HandleAsync(new AddOrderLineCommand(unknown, product.ProductId.Value, 1), CancellationToken.None)),
            ["ChangeOrderLineQuantity"] = Failure(new ChangeOrderLineQuantityCommandHandler(_orders, _limits, _clock)
                .HandleAsync(new ChangeOrderLineQuantityCommand(unknown, Guid.NewGuid(), 1), CancellationToken.None)),
            ["RemoveOrderLine"] = Failure(new RemoveOrderLineCommandHandler(_orders, _clock)
                .HandleAsync(new RemoveOrderLineCommand(unknown, Guid.NewGuid()), CancellationToken.None)),
            ["SetOrderShippingAddress"] = Failure(new SetOrderShippingAddressCommandHandler(_orders, _clock)
                .HandleAsync(new SetOrderShippingAddressCommand(unknown, "a", "b", null, "c", "d", "GB"), CancellationToken.None)),
            ["SubmitOrder"] = Failure(new SubmitOrderCommandHandler(_orders, _limits, _clock)
                .HandleAsync(new SubmitOrderCommand(unknown), CancellationToken.None)),
            ["ConfirmOrder"] = Failure(new ConfirmOrderCommandHandler(_orders, _clock)
                .HandleAsync(new ConfirmOrderCommand(unknown), CancellationToken.None)),
            ["ShipOrder"] = Failure(new ShipOrderCommandHandler(_orders, _clock)
                .HandleAsync(new ShipOrderCommand(unknown), CancellationToken.None)),
            ["CancelOrder"] = Failure(new CancelOrderCommandHandler(_orders, _clock)
                .HandleAsync(new CancelOrderCommand(unknown, "x"), CancellationToken.None)),
        };

        foreach (var (name, outcome) in outcomes)
        {
            (await outcome).Should().Be(ApplicationErrors.OrderNotFound, $"{name} must report a missing order");
        }
    }

    private static async Task<Error> Failure<T>(Task<Result<T>> pending)
    {
        var result = await pending;
        return result.IsFailure ? result.Error : throw new InvalidOperationException("Expected a failure.");
    }
}
