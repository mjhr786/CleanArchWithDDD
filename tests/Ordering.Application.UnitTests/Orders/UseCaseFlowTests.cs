using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Shared.Contracts.Ordering;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;
using Ordering.Application.Orders.EventHandlers;
using Ordering.Application.UnitTests.Support;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.UnitTests.Orders;

/// <summary>
/// The real dispatcher, the real production pipeline, the real handlers and event handlers; only the ports are fakes.
/// This is the closest a unit test gets to "send a command to the application".
/// </summary>
public class UseCaseFlowTests
{
    private readonly Journal _journal = new();
    private readonly InMemoryOrderRepository _orders = new();
    private readonly FakeCatalog _catalog = new();
    private readonly RecordingPublisher _publisher;
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly ICommandDispatcher _dispatcher;

    public UseCaseFlowTests()
    {
        _publisher = new RecordingPublisher(_journal);
        _unitOfWork = new FakeUnitOfWork(_orders, _journal);
        var logger = new RecordingLogger();
        var clock = new FixedClock();
        var limits = new FixedLimits();
        var process = new OrderFulfillmentProcess(new InMemoryFulfillmentStates(), _orders, _publisher, clock);

        var services = new FakeServiceProvider()
            .Add<IApplicationLogger>(logger)
            .Add<IUnitOfWork>(_unitOfWork)
            .Add<ICommandHandler<CreateDraftOrderCommand, Guid>>(new CreateDraftOrderCommandHandler(_orders, clock))
            .Add<ICommandHandler<AddOrderLineCommand, Guid>>(new AddOrderLineCommandHandler(_orders, _catalog, limits, clock))
            .Add<ICommandHandler<SetOrderShippingAddressCommand, Unit>>(new SetOrderShippingAddressCommandHandler(_orders, clock))
            .Add<ICommandHandler<SubmitOrderCommand, Unit>>(new SubmitOrderCommandHandler(_orders, limits, clock))
            .Add<ICommandHandler<CancelOrderCommand, Unit>>(new CancelOrderCommandHandler(_orders, clock))
            .Add<Ordering.Application.Validation.IValidator<CreateDraftOrderCommand>>(new CreateDraftOrderCommandValidator())
            .Add<Ordering.Application.Validation.IValidator<AddOrderLineCommand>>(new AddOrderLineCommandValidator())
            .Add<IDomainEventHandler<OrderSubmitted>>(new OrderSubmittedEventHandler(process))
            .Add<IDomainEventHandler<OrderCancelled>>(new OrderCancelledEventHandler(process));

        _unitOfWork.Dispatcher = new DomainEventDispatcher(services);
        _dispatcher = new CommandDispatcher(services, Pipelines.ForCommands(services));
    }

    private async Task<Guid> SubmittedOrderAsync()
    {
        var product = _catalog.Add("SKU-FLOW", 40m);
        var orderId = (await _dispatcher.SendAsync(new CreateDraftOrderCommand(Builders.Customer.Value), CancellationToken.None)).Value;
        (await _dispatcher.SendAsync(new AddOrderLineCommand(orderId, product.ProductId.Value, 2), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await _dispatcher.SendAsync(new SetOrderShippingAddressCommand(orderId, "Ada", "1 St", null, "London", "N1", "GB"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await _dispatcher.SendAsync(new SubmitOrderCommand(orderId), CancellationToken.None)).IsSuccess.Should().BeTrue();
        return orderId;
    }

    [Fact]
    public async Task Submitting_an_order_publishes_the_integration_event_inside_the_commit_not_after_it()
    {
        _ = await SubmittedOrderAsync();

        _journal.Entries.TakeLast(2).Should().Equal("publish OrderSubmittedIntegrationEvent", "commit");
        var published = _publisher.Published.OfType<OrderSubmittedIntegrationEvent>().Should().ContainSingle().Subject;
        published.Lines.Should().Equal(new OrderedLine("SKU-FLOW", 2));
    }

    [Fact]
    public async Task Every_successful_command_commits_exactly_once()
    {
        _ = await SubmittedOrderAsync();

        _unitOfWork.Commits.Should().Be(4, "create, add line, set address, submit: one commit per command");
    }

    [Fact]
    public async Task A_rejected_submit_commits_nothing_and_publishes_nothing()
    {
        var orderId = (await _dispatcher.SendAsync(new CreateDraftOrderCommand(Builders.Customer.Value), CancellationToken.None)).Value;
        var commitsBefore = _unitOfWork.Commits;

        var result = await _dispatcher.SendAsync(new SubmitOrderCommand(orderId), CancellationToken.None);

        result.FailureOf().Should().Be(OrderErrors.EmptyOrder);
        _unitOfWork.Commits.Should().Be(commitsBefore);
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task An_invalid_request_is_stopped_by_validation_before_any_handler_or_commit()
    {
        var result = await _dispatcher.SendAsync(new CreateDraftOrderCommand(Guid.Empty), CancellationToken.None);

        result.FailureOf().Code.Should().Be("ValidationFailed");
        _orders.All.Should().BeEmpty();
        _unitOfWork.Commits.Should().Be(0);
    }

    [Fact]
    public async Task Cancelling_publishes_the_cancellation_integration_event_and_events_are_not_published_twice()
    {
        var orderId = await SubmittedOrderAsync();
        _publisher.Published.Should().HaveCount(1);

        (await _dispatcher.SendAsync(new CancelOrderCommand(orderId, "OutOfStock"), CancellationToken.None)).IsSuccess.Should().BeTrue();

        _publisher.Published.Select(e => e.GetType()).Should().Equal(typeof(OrderSubmittedIntegrationEvent), typeof(OrderCancelledIntegrationEvent));
    }
}
