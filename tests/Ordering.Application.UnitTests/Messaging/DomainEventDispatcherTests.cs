using Ordering.Application.Messaging;
using Ordering.Application.UnitTests.Support;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;

namespace Ordering.Application.UnitTests.Messaging;

public class DomainEventDispatcherTests
{
    private static readonly OrderDraftStarted SomeEvent = new(OrderId.New(), Ordering.Domain.Customers.CustomerId.New(), FixedClock.DefaultNow);

    private sealed class RecordingHandler(string name, List<string> calls) : IDomainEventHandler<OrderDraftStarted>
    {
        public Task HandleAsync(OrderDraftStarted domainEvent, CancellationToken cancellationToken)
        {
            calls.Add(name);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingHandler : IDomainEventHandler<OrderDraftStarted>
    {
        public Task HandleAsync(OrderDraftStarted domainEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("broker is down");
    }

    [Fact]
    public async Task Every_handler_registered_for_the_event_type_is_called_in_registration_order()
    {
        var calls = new List<string>();
        var services = new FakeServiceProvider()
            .Add<IDomainEventHandler<OrderDraftStarted>>(new RecordingHandler("first", calls))
            .Add<IDomainEventHandler<OrderDraftStarted>>(new RecordingHandler("second", calls));

        await new DomainEventDispatcher(services).DispatchAsync([SomeEvent], CancellationToken.None);

        calls.Should().Equal("first", "second");
    }

    [Fact]
    public async Task An_event_nobody_listens_to_is_fine()
    {
        var act = () => new DomainEventDispatcher(new FakeServiceProvider()).DispatchAsync([SomeEvent], CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task A_failing_handler_propagates_so_the_whole_command_rolls_back()
    {
        var calls = new List<string>();
        var services = new FakeServiceProvider()
            .Add<IDomainEventHandler<OrderDraftStarted>>(new FailingHandler())
            .Add<IDomainEventHandler<OrderDraftStarted>>(new RecordingHandler("after-the-failure", calls));

        var act = () => new DomainEventDispatcher(services).DispatchAsync([SomeEvent], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("broker is down");
        calls.Should().BeEmpty("the failure stops dispatch; the unit of work then rolls back instead of committing half a command");
    }

    [Fact]
    public async Task Handlers_only_receive_events_of_their_own_type()
    {
        var calls = new List<string>();
        var services = new FakeServiceProvider().Add<IDomainEventHandler<OrderDraftStarted>>(new RecordingHandler("draft", calls));
        IDomainEvent other = new OrderShipped(OrderId.New(), FixedClock.DefaultNow);

        await new DomainEventDispatcher(services).DispatchAsync([other], CancellationToken.None);

        calls.Should().BeEmpty();
    }
}
