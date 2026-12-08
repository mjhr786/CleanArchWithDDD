using Inventory.Application.Abstractions;
using Inventory.Application.Errors;
using Inventory.Application.Messaging;
using Inventory.Application.Messaging.Decorators;
using Inventory.Application.Stock.Commands;
using Inventory.Application.Stock.Dtos;
using Inventory.Application.Stock.EventHandlers;
using Inventory.Application.Stock.Queries;
using Inventory.Application.UnitTests.Support;
using Inventory.Application.Validation;
using Inventory.Domain.Reservations;
using Inventory.Domain.Reservations.Events;
using Inventory.Domain.Results;
using Inventory.Domain.Stock;
using Shared.Contracts.Inventory;
using Shared.Contracts.Ordering;
using Shared.Messaging;

namespace Inventory.Application.UnitTests;

public class InventoryApplicationTests
{
    private readonly InMemoryStockItems _items = new();
    private readonly InMemoryReservations _reservations = new();
    private readonly FixedClock _clock = new();

    private static Guid NewOrder() => Guid.NewGuid();

    // ---- command handlers ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reserving_available_stock_succeeds_and_stores_a_Reserved_record()
    {
        var mug = _items.Seed("MUG-WHITE", 5);
        var orderId = NewOrder();

        var result = await new ReserveStockForOrderCommandHandler(_reservations, _items, _clock)
            .HandleAsync(new ReserveStockForOrderCommand(orderId, [new ReserveLine("MUG-WHITE", 2)]), CancellationToken.None);

        result.Value.Should().Be(new ReservationOutcomeDto(orderId, "Reserved", null, null));
        mug.Reserved.Should().Be(2);
        _reservations.All.Should().ContainSingle().Which.Status.Should().Be(ReservationStatus.Reserved);
    }

    [Fact]
    public async Task Not_enough_stock_is_a_SUCCESSFUL_command_with_a_Failed_outcome_that_is_stored()
    {
        var mug = _items.Seed("MUG-WHITE", 1);
        var orderId = NewOrder();

        var result = await new ReserveStockForOrderCommandHandler(_reservations, _items, _clock)
            .HandleAsync(new ReserveStockForOrderCommand(orderId, [new ReserveLine("MUG-WHITE", 3)]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue("a business 'no' is an answer to store and announce, not an error to roll back");
        result.Value.Should().Be(new ReservationOutcomeDto(orderId, "Failed", "InsufficientStock", "MUG-WHITE"));
        mug.Reserved.Should().Be(0);
        _reservations.All.Should().ContainSingle().Which.Status.Should().Be(ReservationStatus.Failed);
    }

    [Fact]
    public async Task INV_INV_07_a_second_request_for_the_same_order_returns_the_first_answer_and_reserves_nothing_more()
    {
        var mug = _items.Seed("MUG-WHITE", 5);
        var handler = new ReserveStockForOrderCommandHandler(_reservations, _items, _clock);
        var command = new ReserveStockForOrderCommand(NewOrder(), [new ReserveLine("MUG-WHITE", 2)]);
        await handler.HandleAsync(command, CancellationToken.None);

        var again = await handler.HandleAsync(command, CancellationToken.None);

        again.Value.Status.Should().Be("Reserved");
        mug.Reserved.Should().Be(2, "not 4");
        _reservations.All.Should().ContainSingle();
    }

    [Fact]
    public async Task A_malformed_sku_that_slipped_past_validation_is_a_failure_not_a_crash()
    {
        var result = await new ReserveStockForOrderCommandHandler(_reservations, _items, _clock)
            .HandleAsync(new ReserveStockForOrderCommand(NewOrder(), [new ReserveLine("!!", 1)]), CancellationToken.None);

        result.Error.Should().Be(StockErrors.InvalidSku);
    }

    [Fact]
    public async Task Releasing_gives_the_stock_back_and_the_second_release_is_a_harmless_no_op()
    {
        var mug = _items.Seed("MUG-WHITE", 5);
        var orderId = NewOrder();
        await new ReserveStockForOrderCommandHandler(_reservations, _items, _clock)
            .HandleAsync(new ReserveStockForOrderCommand(orderId, [new ReserveLine("MUG-WHITE", 2)]), CancellationToken.None);
        var release = new ReleaseStockForOrderCommandHandler(_reservations, _items, _clock);

        var first = await release.HandleAsync(new ReleaseStockForOrderCommand(orderId), CancellationToken.None);
        var second = await release.HandleAsync(new ReleaseStockForOrderCommand(orderId), CancellationToken.None);

        (first.Value, second.Value).Should().Be((true, false));
        mug.Reserved.Should().Be(0);
    }

    [Fact]
    public async Task Releasing_an_order_with_no_reservation_succeeds_because_messages_arrive_in_any_order()
    {
        var result = await new ReleaseStockForOrderCommandHandler(_reservations, _items, _clock)
            .HandleAsync(new ReleaseStockForOrderCommand(NewOrder()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Fact]
    public async Task Replenishing_an_unknown_sku_creates_it_and_an_existing_one_grows()
    {
        var handler = new ReplenishStockCommandHandler(_items, _clock);

        (await handler.HandleAsync(new ReplenishStockCommand("NEW-ITEM", 4), CancellationToken.None)).Value.Should().Be(4);
        (await handler.HandleAsync(new ReplenishStockCommand("NEW-ITEM", 6), CancellationToken.None)).Value.Should().Be(10);

        _items.All.Should().ContainSingle();
    }

    [Fact]
    public async Task The_stock_level_query_reads_through_the_read_port_and_reports_a_missing_sku()
    {
        var reads = new FakeStockReads();
        reads.Levels["MUG-WHITE"] = new StockLevelDto("MUG-WHITE", 5, 2, 3);
        var handler = new GetStockLevelQueryHandler(reads);

        (await handler.HandleAsync(new GetStockLevelQuery(" mug-white "), CancellationToken.None)).Value.Available.Should().Be(3);
        (await handler.HandleAsync(new GetStockLevelQuery("GHOST-ITEM"), CancellationToken.None)).Error.Should().Be(ApplicationErrors.StockItemNotFound);
    }

    // ---- validation ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_reservation_command_is_validated_for_shape()
    {
        var validator = new ReserveStockForOrderCommandValidator();

        validator.Validate(new ReserveStockForOrderCommand(Guid.Empty, [])).Should().HaveCount(2);
        validator.Validate(new ReserveStockForOrderCommand(NewOrder(), [new ReserveLine("", 0)])).Select(failure => failure.PropertyName)
            .Should().BeEquivalentTo(["Lines[0].Sku", "Lines[0].Quantity"]);
        validator.Validate(new ReserveStockForOrderCommand(NewOrder(), [new ReserveLine("MUG-WHITE", 1)])).Should().BeEmpty();
    }

    // ---- the concurrency retry decorator ------------------------------------------------------------------------------

    private sealed record PingCommand : ICommand<string>;

    private sealed class ScriptedHandler(params Result<string>[] results) : ICommandHandler<PingCommand, string>
    {
        private int _next;

        public int Calls { get; private set; }

        public Task<Result<string>> HandleAsync(PingCommand command, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(results[Math.Min(_next++, results.Length - 1)]);
        }
    }

    private static Result<string> Conflict => Result.Failure<string>(ApplicationErrors.ConcurrencyConflict);

    private static ConcurrencyRetryCommandDecorator<PingCommand, string> Retry(ScriptedHandler inner, int maxAttempts = 3) =>
        new(inner, new ConcurrencyRetryOptions { MaxAttempts = maxAttempts }, new RecordingLogger());

    [Fact]
    public async Task A_conflict_is_retried_and_the_first_success_is_returned()
    {
        var inner = new ScriptedHandler(Conflict, Conflict, Result.Success("done"));

        var result = await Retry(inner).HandleAsync(new PingCommand(), CancellationToken.None);

        result.Value.Should().Be("done");
        inner.Calls.Should().Be(3);
    }

    [Fact]
    public async Task After_the_attempt_limit_the_command_fails_with_the_clear_exhausted_error()
    {
        var inner = new ScriptedHandler(Conflict);

        var result = await Retry(inner, maxAttempts: 4).HandleAsync(new PingCommand(), CancellationToken.None);

        result.Error.Should().Be(ApplicationErrors.ConcurrencyRetriesExhausted);
        inner.Calls.Should().Be(4);
    }

    [Fact]
    public async Task A_business_failure_is_returned_at_once_without_a_retry()
    {
        var inner = new ScriptedHandler(Result.Failure<string>(StockErrors.InsufficientStock));

        var result = await Retry(inner).HandleAsync(new PingCommand(), CancellationToken.None);

        result.Error.Should().Be(StockErrors.InsufficientStock);
        inner.Calls.Should().Be(1);
    }

    [Fact]
    public async Task An_exception_is_never_retried()
    {
        var decorator = new ConcurrencyRetryCommandDecorator<PingCommand, string>(
            new ThrowingHandler(),
            new ConcurrencyRetryOptions(),
            new RecordingLogger());

        var act = () => decorator.HandleAsync(new PingCommand(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed class ThrowingHandler : ICommandHandler<PingCommand, string>
    {
        public Task<Result<string>> HandleAsync(PingCommand command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("bug");
    }

    // ---- the real production pipeline ---------------------------------------------------------------------------------

    private (ICommandDispatcher Dispatcher, FakeUnitOfWork UnitOfWork) Pipeline(int maxAttempts = 3)
    {
        var unitOfWork = new FakeUnitOfWork();
        var logger = new RecordingLogger();
        var services = new FakeServiceProvider()
            .Add<IApplicationLogger>(logger)
            .Add<IUnitOfWork>(unitOfWork)
            .Add(new ConcurrencyRetryOptions { MaxAttempts = maxAttempts })
            .Add<ICommandHandler<ReserveStockForOrderCommand, ReservationOutcomeDto>>(new ReserveStockForOrderCommandHandler(_reservations, _items, _clock))
            .Add<IValidator<ReserveStockForOrderCommand>>(new ReserveStockForOrderCommandValidator());
        return (new CommandDispatcher(services, Pipelines.ForCommands(services)), unitOfWork);
    }

    [Fact]
    public async Task The_pipeline_retries_a_conflicting_commit_by_running_the_handler_again_on_fresh_data()
    {
        _items.Seed("MUG-WHITE", 5);
        var (dispatcher, unitOfWork) = Pipeline();
        unitOfWork.FailWith.Enqueue(ApplicationErrors.ConcurrencyConflict);

        var result = await dispatcher.SendAsync(new ReserveStockForOrderCommand(NewOrder(), [new ReserveLine("MUG-WHITE", 1)]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        (unitOfWork.Attempts, unitOfWork.Commits).Should().Be((2, 1));
    }

    [Fact]
    public async Task The_pipeline_rejects_a_malformed_command_before_any_commit_and_without_retrying()
    {
        var (dispatcher, unitOfWork) = Pipeline();

        var result = await dispatcher.SendAsync(new ReserveStockForOrderCommand(Guid.Empty, []), CancellationToken.None);

        result.Error.Code.Should().Be("ValidationFailed");
        unitOfWork.Attempts.Should().Be(0);
    }

    // ---- the inbox decorator ------------------------------------------------------------------------------------------

    private sealed class CountingHandler : IIntegrationEventHandler<OrderCancelledIntegrationEvent>
    {
        public int Calls { get; private set; }

        public Task HandleAsync(OrderCancelledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private static OrderCancelledIntegrationEvent Cancelled() =>
        new(Guid.NewGuid(), Guid.NewGuid(), FixedClock.DefaultNow, Guid.NewGuid(), "reason");

    [Fact]
    public async Task The_inbox_decorator_records_a_new_message_sets_the_correlation_id_and_runs_the_handler()
    {
        var inner = new CountingHandler();
        var inbox = new FakeInbox();
        var context = new MessageContext();
        var message = Cancelled();

        await new InboxIntegrationEventHandler<OrderCancelledIntegrationEvent>(inner, inbox, _clock, new RecordingLogger(), context)
            .HandleAsync(message, CancellationToken.None);

        inner.Calls.Should().Be(1);
        inbox.Recorded.Should().ContainSingle().Which.Should().Be((message.EventId, nameof(OrderCancelledIntegrationEvent)));
        context.CorrelationId.Should().Be(message.CorrelationId, "replies must carry the conversation's correlation id");
    }

    [Fact]
    public async Task The_inbox_decorator_ignores_a_message_it_has_already_handled()
    {
        var inner = new CountingHandler();
        var inbox = new FakeInbox();
        var message = Cancelled();
        inbox.Processed.Add(message.EventId);

        await new InboxIntegrationEventHandler<OrderCancelledIntegrationEvent>(inner, inbox, _clock, new RecordingLogger(), new MessageContext())
            .HandleAsync(message, CancellationToken.None);

        inner.Calls.Should().Be(0);
        inbox.Recorded.Should().BeEmpty();
    }

    // ---- domain event -> integration event ----------------------------------------------------------------------------

    [Fact]
    public async Task StockReserved_is_translated_into_the_published_contract_with_the_conversations_correlation_id()
    {
        var publisher = new RecordingPublisher();
        var context = new MessageContext { CorrelationId = Guid.NewGuid() };
        var orderId = NewOrder();
        var domainEvent = new StockReserved(new ReservationId(orderId), [new ReservedStock(Sku.Create("MUG-WHITE").Value, Quantity.Create(2).Value)], FixedClock.DefaultNow);

        await new StockReservedEventHandler(publisher, context).HandleAsync(domainEvent, CancellationToken.None);

        var published = publisher.Published.Should().ContainSingle().Subject.Should().BeOfType<StockReservedIntegrationEvent>().Subject;
        published.OrderId.Should().Be(orderId);
        published.CorrelationId.Should().Be(context.CorrelationId);
        published.EventId.Should().NotBeEmpty();
        published.Lines.Should().Equal(new ReservedLine("MUG-WHITE", 2));
    }

    [Theory]
    [InlineData(ReservationFailure.InsufficientStock, StockReservationFailureReason.InsufficientStock)]
    [InlineData(ReservationFailure.UnknownSku, StockReservationFailureReason.UnknownSku)]
    public async Task StockReservationFailed_carries_a_machine_readable_reason(ReservationFailure failure, StockReservationFailureReason expected)
    {
        var publisher = new RecordingPublisher();
        var domainEvent = new StockReservationFailed(new ReservationId(NewOrder()), failure, Sku.Create("MUG-WHITE").Value, FixedClock.DefaultNow);

        await new StockReservationFailedEventHandler(publisher, new MessageContext()).HandleAsync(domainEvent, CancellationToken.None);

        var published = publisher.Published.Single().Should().BeOfType<StockReservationFailedIntegrationEvent>().Subject;
        (published.Reason, published.Sku).Should().Be((expected, "MUG-WHITE"));
    }
}
