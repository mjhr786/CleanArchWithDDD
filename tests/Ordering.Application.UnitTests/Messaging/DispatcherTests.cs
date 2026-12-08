using Ordering.Application.Messaging;
using Ordering.Application.UnitTests.Support;

namespace Ordering.Application.UnitTests.Messaging;

public class DispatcherTests
{
    [Fact]
    public async Task A_command_reaches_its_handler_and_the_result_comes_back()
    {
        var journal = new Journal();
        var services = new FakeServiceProvider().Add<ICommandHandler<PingCommand, string>>(new PingHandler(journal));
        var dispatcher = new CommandDispatcher(services, []);

        var result = await dispatcher.SendAsync(new PingCommand("Ada"), CancellationToken.None);

        result.Value.Should().Be("pong Ada");
        journal.Entries.Should().Equal("handler");
    }

    [Fact]
    public async Task A_command_without_a_registered_handler_fails_loudly_with_the_command_name()
    {
        var dispatcher = new CommandDispatcher(new FakeServiceProvider(), []);

        var act = () => dispatcher.SendAsync(new PingCommand("Ada"), CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(PingCommand));
    }

    [Fact]
    public async Task A_null_command_is_a_programming_error()
    {
        var dispatcher = new CommandDispatcher(new FakeServiceProvider(), []);

        var act = () => dispatcher.SendAsync<string>(null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task The_first_decorator_in_the_list_is_the_outermost()
    {
        var journal = new Journal();
        var services = new FakeServiceProvider().Add<ICommandHandler<PingCommand, string>>(new PingHandler(journal));
        var dispatcher = new CommandDispatcher(
            services,
            [new TraceDecoratorFactory("A", journal), new TraceDecoratorFactory("B", journal), new TraceDecoratorFactory("C", journal)]);

        await dispatcher.SendAsync(new PingCommand("x"), CancellationToken.None);

        journal.Entries.Should().Equal("A:before", "B:before", "C:before", "handler", "C:after", "B:after", "A:after");
    }

    [Fact]
    public async Task A_query_reaches_its_handler()
    {
        var services = new FakeServiceProvider().Add<IQueryHandler<PingQuery, string>>(new PingQueryHandler());
        var dispatcher = new QueryDispatcher(services, []);

        var result = await dispatcher.QueryAsync(new PingQuery("Ada"), CancellationToken.None);

        result.Value.Should().Be("pong Ada");
    }

    [Fact]
    public async Task A_query_without_a_registered_handler_fails_loudly()
    {
        var dispatcher = new QueryDispatcher(new FakeServiceProvider(), []);

        var act = () => dispatcher.QueryAsync(new PingQuery("Ada"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
