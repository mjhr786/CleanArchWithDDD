using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Messaging.Decorators;
using Ordering.Application.UnitTests.Support;
using Ordering.Application.Validation;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.UnitTests.Messaging;

/// <summary>Each decorator on its own, wrapped around the tiny Ping handler.</summary>
public class DecoratorTests
{
    private readonly Journal _journal = new();
    private readonly RecordingLogger _logger = new();
    private readonly InMemoryOrderRepository _orders = new();

    // ---- Validation ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Validation_rejects_a_malformed_command_without_calling_the_handler()
    {
        var handler = new ValidationCommandDecorator<PingCommand, string>(new PingHandler(_journal), [new PingValidator()]);

        var result = await handler.HandleAsync(new PingCommand(" "), CancellationToken.None);

        result.FailureOf().Code.Should().Be(ErrorCodes.Validation);
        result.Error.Description.Should().Be("Name: is required.");
        _journal.Entries.Should().BeEmpty("the handler must not run for an invalid request");
    }

    [Fact]
    public async Task Validation_reports_the_failures_of_all_validators_together()
    {
        var handler = new ValidationCommandDecorator<PingCommand, string>(new PingHandler(_journal), [new PingValidator(), new PingValidator()]);

        var result = await handler.HandleAsync(new PingCommand(null), CancellationToken.None);

        result.Error.Description.Should().Be("Name: is required.; Name: is required.");
    }

    [Fact]
    public async Task Validation_lets_a_valid_command_through_and_a_command_without_validators_too()
    {
        var withValidator = new ValidationCommandDecorator<PingCommand, string>(new PingHandler(_journal), [new PingValidator()]);
        var withoutValidator = new ValidationCommandDecorator<PingCommand, string>(new PingHandler(_journal), []);

        (await withValidator.HandleAsync(new PingCommand("ok"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await withoutValidator.HandleAsync(new PingCommand(null), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Validation_decorator_factory_finds_the_validators_registered_for_the_command()
    {
        var services = new FakeServiceProvider().Add<IValidator<PingCommand>>(new PingValidator());
        var decorated = new ValidationCommandDecoratorFactory(services).Decorate<PingCommand, string>(new PingHandler(_journal));

        var result = await decorated.HandleAsync(new PingCommand(null), CancellationToken.None);

        result.FailureOf().Code.Should().Be(ErrorCodes.Validation);
    }

    [Fact]
    public async Task Query_validation_rejects_a_malformed_query()
    {
        var handler = new ValidationQueryDecorator<PingQuery, string>(new PingQueryHandler(), [new PingQueryValidator()]);

        var result = await handler.HandleAsync(new PingQuery(null), CancellationToken.None);

        result.FailureOf().Code.Should().Be(ErrorCodes.Validation);
    }

    // ---- Unit of work -------------------------------------------------------------------------------------------

    [Fact]
    public async Task UnitOfWork_runs_the_handler_then_commits()
    {
        var unitOfWork = new FakeUnitOfWork(_orders, _journal);
        var handler = new UnitOfWorkCommandDecorator<PingCommand, string>(new PingHandler(_journal), unitOfWork);

        var result = await handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _journal.Entries.Should().Equal("handler", "commit");
    }

    [Fact]
    public async Task UnitOfWork_dispatches_events_inside_the_commit_before_it_completes()
    {
        var unitOfWork = new FakeUnitOfWork(_orders, _journal);
        var dispatcher = new RecordingEventDispatcher(_journal);
        unitOfWork.Dispatcher = dispatcher;
        _ = Builders.Draft(_orders, clearEvents: false); // raises OrderDraftStarted
        var handler = new UnitOfWorkCommandDecorator<PingCommand, string>(new PingHandler(_journal), unitOfWork);

        await handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        _journal.Entries.Should().Equal("handler", "dispatch 1 event(s)", "commit");
        dispatcher.Dispatched.Should().ContainSingle().Which.Should().BeOfType<OrderDraftStarted>();
    }

    [Fact]
    public async Task UnitOfWork_does_not_commit_when_the_handler_fails()
    {
        var unitOfWork = new FakeUnitOfWork(_orders, _journal);
        var handler = new UnitOfWorkCommandDecorator<PingCommand, string>(new PingHandler(_journal), unitOfWork);

        var result = await handler.HandleAsync(new PingCommand("reject"), CancellationToken.None);

        result.FailureOf().Code.Should().Be("Rejected");
        unitOfWork.Commits.Should().Be(0);
        _journal.Entries.Should().Equal("handler");
    }

    [Fact]
    public async Task UnitOfWork_returns_a_failed_commit_as_the_commands_failure()
    {
        var unitOfWork = new FakeUnitOfWork(_orders, _journal) { FailCommitWith = ApplicationErrors.ConcurrencyConflict };
        var handler = new UnitOfWorkCommandDecorator<PingCommand, string>(new PingHandler(_journal), unitOfWork);

        var result = await handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        result.FailureOf().Should().Be(ApplicationErrors.ConcurrencyConflict);
    }

    [Fact]
    public async Task UnitOfWork_lets_a_commit_exception_propagate()
    {
        var unitOfWork = new FakeUnitOfWork(_orders, _journal) { ThrowOnCommit = new InvalidOperationException("disk full") };
        var handler = new UnitOfWorkCommandDecorator<PingCommand, string>(new PingHandler(_journal), unitOfWork);

        var act = () => handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("disk full");
    }

    // ---- Logging ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Logging_writes_start_and_success()
    {
        var handler = new LoggingCommandDecorator<PingCommand, string>(new PingHandler(_journal), _logger);

        await handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        _logger.Lines.Should().HaveCount(2);
        _logger.Lines[0].Should().Be("INFO Handling command PingCommand");
        _logger.Lines[1].Should().StartWith("INFO Command PingCommand succeeded in ");
    }

    [Fact]
    public async Task Logging_writes_a_warning_with_the_error_code_for_a_rejected_command_and_returns_the_result_unchanged()
    {
        var handler = new LoggingCommandDecorator<PingCommand, string>(new PingHandler(_journal), _logger);

        var result = await handler.HandleAsync(new PingCommand("reject"), CancellationToken.None);

        result.FailureOf().Code.Should().Be("Rejected");
        _logger.Lines.Should().Contain(line => line.StartsWith("WARN Command PingCommand was rejected with Rejected in ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logging_never_writes_the_command_contents()
    {
        var handler = new LoggingCommandDecorator<PingCommand, string>(new PingHandler(_journal), _logger);

        await handler.HandleAsync(new PingCommand("SECRET-PERSONAL-DATA"), CancellationToken.None);

        _logger.Lines.Should().NotContain(line => line.Contains("SECRET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Logging_logs_a_crash_and_rethrows_it()
    {
        var crashing = new ThrowingHandler();
        var handler = new LoggingCommandDecorator<PingCommand, string>(crashing, _logger);

        var act = () => handler.HandleAsync(new PingCommand("x"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _logger.Lines.Should().Contain("ERROR Command PingCommand crashed [InvalidOperationException]");
    }

    [Fact]
    public async Task Query_logging_writes_success_and_rejection()
    {
        var ok = new LoggingQueryDecorator<PingQuery, string>(new PingQueryHandler(), _logger);

        await ok.HandleAsync(new PingQuery("x"), CancellationToken.None);

        _logger.Lines.Should().ContainSingle().Which.Should().StartWith("INFO Query PingQuery succeeded in ");
    }

    private sealed class ThrowingHandler : ICommandHandler<PingCommand, string>
    {
        public Task<Ordering.Domain.Results.Result<string>> HandleAsync(PingCommand command, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }
}
