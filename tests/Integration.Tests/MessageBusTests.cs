using Shared.Contracts;
using Shared.Contracts.Ordering;
using Shared.Messaging;

namespace Integration.Tests;

/// <summary>
/// The in-memory bus on its own: asynchronous, at-least-once, no ordering promise, deterministic to drain. These are the
/// guarantees every consumer in the system is written against, so they are pinned down here.
/// </summary>
public class MessageBusTests
{
    private static OrderCancelledIntegrationEvent Message(string reason) =>
        new(Guid.NewGuid(), Guid.NewGuid(), new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero), Guid.NewGuid(), reason);

    private static MessageSubscription Cancelled(string consumer, Func<OrderCancelledIntegrationEvent, Task> handler) =>
        MessageSubscription.For<OrderCancelledIntegrationEvent>(consumer, (message, _) => handler(message));

    [Fact]
    public async Task Publishing_only_enqueues_nothing_is_handled_until_the_bus_is_drained()
    {
        var handled = new List<string>();
        var bus = new InMemoryMessageBus([Cancelled("a", e => { handled.Add(e.Reason); return Task.CompletedTask; })]);

        await bus.PublishAsync(Message("one"), CancellationToken.None);

        handled.Should().BeEmpty("delivery is asynchronous: this is what makes the system eventually consistent");
        bus.PendingDeliveries.Should().Be(1);

        await bus.DrainAsync();

        handled.Should().Equal("one");
        bus.PendingDeliveries.Should().Be(0);
    }

    [Fact]
    public async Task Every_matching_subscription_gets_its_own_copy_and_other_event_types_are_not_delivered()
    {
        var seenByA = 0;
        var seenByB = 0;
        var seenOther = 0;
        var bus = new InMemoryMessageBus(
        [
            Cancelled("a", _ => { seenByA++; return Task.CompletedTask; }),
            Cancelled("b", _ => { seenByB++; return Task.CompletedTask; }),
            MessageSubscription.For<OrderSubmittedIntegrationEvent>("c", (_, _) => { seenOther++; return Task.CompletedTask; }),
        ]);

        await bus.PublishAsync(Message("x"), CancellationToken.None);
        await bus.DrainAsync();

        (seenByA, seenByB, seenOther).Should().Be((1, 1, 0));
    }

    [Fact]
    public async Task A_handler_that_fails_is_retried_until_it_succeeds()
    {
        var attempts = 0;
        var bus = new InMemoryMessageBus([Cancelled("a", _ =>
        {
            attempts++;
            return attempts < 3 ? throw new InvalidOperationException("boom") : Task.CompletedTask;
        })]);

        await bus.PublishAsync(Message("x"), CancellationToken.None);
        await bus.DrainAsync();

        attempts.Should().Be(3);
        bus.DeadLetters.Should().BeEmpty();
    }

    [Fact]
    public async Task A_handler_that_never_succeeds_ends_in_the_dead_letter_list_after_the_maximum_attempts()
    {
        var attempts = 0;
        var bus = new InMemoryMessageBus(
            [Cancelled("a", _ => { attempts++; throw new InvalidOperationException("always"); })],
            new MessageBusOptions { MaxDeliveryAttempts = 4 });

        await bus.PublishAsync(Message("x"), CancellationToken.None);
        await bus.DrainAsync();

        attempts.Should().Be(4);
        var deadLetter = bus.DeadLetters.Should().ContainSingle().Subject;
        deadLetter.Consumer.Should().Be("a");
        deadLetter.Error.Should().Be("always");
    }

    [Fact]
    public async Task The_bus_makes_no_ordering_promise_a_retried_message_arrives_after_a_later_one()
    {
        var handled = new List<string>();
        var failedOnce = false;
        var bus = new InMemoryMessageBus([Cancelled("a", e =>
        {
            if (e.Reason == "first" && !failedOnce)
            {
                failedOnce = true;
                throw new InvalidOperationException("transient");
            }

            handled.Add(e.Reason);
            return Task.CompletedTask;
        })]);

        await bus.PublishAsync(Message("first"), CancellationToken.None);
        await bus.PublishAsync(Message("second"), CancellationToken.None);
        await bus.DrainAsync();

        handled.Should().Equal("second", "first");
    }

    [Fact]
    public async Task Publishing_the_same_event_twice_delivers_it_twice_the_bus_does_not_deduplicate()
    {
        var count = 0;
        var bus = new InMemoryMessageBus([Cancelled("a", _ => { count++; return Task.CompletedTask; })]);
        var message = Message("x");

        await bus.PublishAsync(message, CancellationToken.None);
        await bus.PublishAsync(message, CancellationToken.None);
        await bus.DrainAsync();

        count.Should().Be(2, "at-least-once: deduplication is the CONSUMER's job (inbox)");
    }

    [Fact]
    public async Task Messages_published_by_handlers_are_drained_in_the_same_call()
    {
        InMemoryMessageBus? bus = null;
        var secondHandled = false;
        bus = new InMemoryMessageBus(
        [
            Cancelled("a", _ => bus!.PublishAsync(
                new OrderSubmittedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch, Guid.NewGuid(), []),
                CancellationToken.None)),
            MessageSubscription.For<OrderSubmittedIntegrationEvent>("b", (_, _) => { secondHandled = true; return Task.CompletedTask; }),
        ]);

        await bus.PublishAsync(Message("x"), CancellationToken.None);
        await bus.DrainAsync();

        secondHandled.Should().BeTrue();
    }

    [Fact]
    public async Task The_background_pump_delivers_messages_as_they_arrive_until_it_is_cancelled()
    {
        var delivered = new TaskCompletionSource();
        var bus = new InMemoryMessageBus([Cancelled("a", _ => { delivered.TrySetResult(); return Task.CompletedTask; })]);
        using var stop = new CancellationTokenSource();
        var pump = bus.RunAsync(stop.Token);

        await bus.PublishAsync(Message("x"), CancellationToken.None);
        await delivered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await stop.CancelAsync();
        await pump;
    }

    [Fact]
    public void Integration_events_are_plain_records_that_carry_an_event_id_and_a_correlation_id()
    {
        IntegrationEvent message = Message("x");

        message.EventId.Should().NotBeEmpty();
        message.CorrelationId.Should().NotBeEmpty();
    }
}
