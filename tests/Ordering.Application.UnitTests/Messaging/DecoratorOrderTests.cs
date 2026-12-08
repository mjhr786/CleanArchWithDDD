using Ordering.Application.Abstractions;
using Ordering.Application.Messaging;
using Ordering.Application.Messaging.Decorators;
using Ordering.Application.UnitTests.Support;
using Ordering.Application.Validation;

namespace Ordering.Application.UnitTests.Messaging;

/// <summary>
/// THE ORDER OF DECORATORS IS BEHAVIOUR. The same three decorators, wired in a different order, produce different logs.
/// Each test states one consequence; docs/04-application-layer/use-cases-and-handlers.md walks through them.
/// </summary>
public class DecoratorOrderTests
{
    private readonly Journal _journal = new();
    private readonly RecordingLogger _logger = new();
    private readonly InMemoryOrderRepository _orders = new();
    private readonly FakeUnitOfWork _unitOfWork;

    public DecoratorOrderTests()
    {
        _unitOfWork = new FakeUnitOfWork(_orders, _journal);
    }

    private ICommandDispatcher Dispatcher(params ICommandDecoratorFactory[] outermostFirst)
    {
        var services = new FakeServiceProvider()
            .Add<ICommandHandler<PingCommand, string>>(new PingHandler(_journal))
            .Add<IValidator<PingCommand>>(new PingValidator());
        return new CommandDispatcher(services, outermostFirst);
    }

    private ICommandDecoratorFactory Logging() => new LoggingCommandDecoratorFactory(_logger);

    private ICommandDecoratorFactory Validation() =>
        new ValidationCommandDecoratorFactory(new FakeServiceProvider().Add<IValidator<PingCommand>>(new PingValidator()));

    private ICommandDecoratorFactory UnitOfWork() => new UnitOfWorkCommandDecoratorFactory(_unitOfWork);

    [Fact]
    public void Production_order_is_Logging_then_Validation_then_UnitOfWork()
    {
        var services = new FakeServiceProvider()
            .Add<IApplicationLogger>(_logger)
            .Add<IUnitOfWork>(_unitOfWork);

        var order = Pipelines.ForCommands(services).Select(factory => factory.GetType()).ToList();

        order.Should().Equal(
            typeof(LoggingCommandDecoratorFactory),
            typeof(ValidationCommandDecoratorFactory),
            typeof(UnitOfWorkCommandDecoratorFactory));
    }

    [Fact]
    public async Task Logging_outermost_sees_requests_that_validation_rejected()
    {
        await Dispatcher(Logging(), Validation(), UnitOfWork()).SendAsync(new PingCommand(null), CancellationToken.None);

        _logger.Lines.Should().Contain(line => line.StartsWith("WARN Command PingCommand was rejected with ValidationFailed", StringComparison.Ordinal));
        _journal.Entries.Should().BeEmpty("neither the handler nor the unit of work ran");
    }

    [Fact]
    public async Task Logging_inside_validation_never_hears_about_rejected_requests()
    {
        await Dispatcher(Validation(), Logging(), UnitOfWork()).SendAsync(new PingCommand(null), CancellationToken.None);

        _logger.Lines.Should().BeEmpty("a request rejected by validation never reached the logging decorator: invisible in the logs");
    }

    [Fact]
    public async Task Logging_outermost_records_a_failed_commit_as_a_crash()
    {
        _unitOfWork.ThrowOnCommit = new InvalidOperationException("database is locked");

        var act = () => Dispatcher(Logging(), Validation(), UnitOfWork()).SendAsync(new PingCommand("x"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _logger.Lines.Should().Contain("ERROR Command PingCommand crashed [InvalidOperationException]");
    }

    [Fact]
    public async Task Logging_inside_the_unit_of_work_reports_success_for_a_request_whose_commit_failed()
    {
        _unitOfWork.ThrowOnCommit = new InvalidOperationException("database is locked");

        var act = () => Dispatcher(UnitOfWork(), Logging()).SendAsync(new PingCommand("x"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _logger.Lines.Should().Contain(line => line.StartsWith("INFO Command PingCommand succeeded", StringComparison.Ordinal),
            "the logger only wrapped the handler, which did succeed; the failed commit happened outside it. The log lies.");
        _logger.Lines.Should().NotContain(line => line.StartsWith("ERROR", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_valid_command_through_the_production_order_is_handled_then_committed()
    {
        var result = await Dispatcher(Logging(), Validation(), UnitOfWork()).SendAsync(new PingCommand("Ada"), CancellationToken.None);

        result.Value.Should().Be("pong Ada");
        _journal.Entries.Should().Equal("handler", "commit");
    }
}
