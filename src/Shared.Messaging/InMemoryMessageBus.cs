using System.Collections.Concurrent;
using System.Threading.Channels;
using Shared.Contracts;

namespace Shared.Messaging;

/// <summary>
/// An in-process bus built on <see cref="Channel{T}"/>, so the whole flow runs with nothing but the .NET SDK.
/// <list type="bullet">
/// <item><b>Asynchronous.</b> <see cref="PublishAsync"/> only enqueues one delivery per matching subscription and returns.
/// Nothing is handled until a pump reads the channel: <see cref="RunAsync"/> in the running application (the Api hosts it
/// in a background service), <see cref="DrainAsync"/> in tests. The system is therefore genuinely eventually consistent.</item>
/// <item><b>At least once.</b> A handler that throws is retried (the delivery goes to the back of the queue) up to
/// <see cref="MessageBusOptions.MaxDeliveryAttempts"/> times, then lands in <see cref="DeadLetters"/>. This stands in for a
/// broker's redelivery and dead-letter queue.</item>
/// <item><b>No ordering promise.</b> Deliveries to ONE subscription come out in publish order here, but retries re-queue at the
/// back, and the contract (<see cref="IIntegrationEventBus"/>) says consumers must not rely on order. Tests exercise out-of-order
/// explicitly by publishing in a different order.</item>
/// <item><b>Deterministic for tests.</b> <see cref="DrainAsync"/> processes deliveries one at a time, on the caller's thread,
/// until the queue is empty (including retries and messages published by handlers). No timers, no sleeps.</item>
/// </list>
/// Swapping it for a real broker means writing another <see cref="IIntegrationEventBus"/> and replacing the subscriptions with
/// queue bindings. Domain and Application code do not change.
/// </summary>
public sealed class InMemoryMessageBus : IIntegrationEventBus
{
    private readonly IReadOnlyList<MessageSubscription> _subscriptions;
    private readonly MessageBusOptions _options;
    private readonly Channel<Delivery> _channel = Channel.CreateUnbounded<Delivery>();
    private readonly ConcurrentQueue<IntegrationEvent> _published = new();
    private readonly ConcurrentQueue<DeadLetter> _deadLetters = new();
    private int _pending;

    public InMemoryMessageBus(IEnumerable<MessageSubscription> subscriptions, MessageBusOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        _subscriptions = subscriptions.ToList();
        _options = options ?? new MessageBusOptions();
    }

    /// <summary>Every event ever published, duplicates included (tests use it to see what crossed the boundary).</summary>
    public IReadOnlyCollection<IntegrationEvent> Published => _published;

    /// <summary>Deliveries that failed <see cref="MessageBusOptions.MaxDeliveryAttempts"/> times.</summary>
    public IReadOnlyCollection<DeadLetter> DeadLetters => _deadLetters;

    /// <summary>Deliveries waiting to be handled (including retries).</summary>
    public int PendingDeliveries => Volatile.Read(ref _pending);

    public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _published.Enqueue(integrationEvent);

        foreach (var subscription in _subscriptions.Where(subscription => subscription.EventType.IsInstanceOfType(integrationEvent)))
        {
            Enqueue(new Delivery(subscription, integrationEvent, Attempt: 1));
        }

        return Task.CompletedTask;
    }

    /// <summary>Handles at most one waiting delivery. Returns false when nothing was waiting.</summary>
    public async Task<bool> DeliverNextAsync(CancellationToken cancellationToken)
    {
        if (!_channel.Reader.TryRead(out var delivery))
        {
            return false;
        }

        await DeliverAsync(delivery, cancellationToken);
        return true;
    }

    /// <summary>Handles deliveries until none are left. Returns how many delivery ATTEMPTS were made.</summary>
    public async Task<int> DrainAsync(CancellationToken cancellationToken = default)
    {
        var attempts = 0;
        while (await DeliverNextAsync(cancellationToken))
        {
            attempts++;
        }

        return attempts;
    }

    /// <summary>The background pump: handles deliveries as they arrive until cancelled.</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var delivery in _channel.Reader.ReadAllAsync(stoppingToken))
            {
                await DeliverAsync(delivery, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    private void Enqueue(Delivery delivery)
    {
        Interlocked.Increment(ref _pending);
        _channel.Writer.TryWrite(delivery);
    }

    private async Task DeliverAsync(Delivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            await delivery.Subscription.Handle(delivery.Event, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (delivery.Attempt >= _options.MaxDeliveryAttempts)
            {
                _deadLetters.Enqueue(new DeadLetter(delivery.Subscription.Consumer, delivery.Event, exception.Message));
            }
            else
            {
                Enqueue(delivery with { Attempt = delivery.Attempt + 1 });
            }
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    private sealed record Delivery(MessageSubscription Subscription, IntegrationEvent Event, int Attempt);
}

/// <summary>A message that could not be handled after every attempt. A real system alerts a human and offers a "redrive" button.</summary>
public sealed record DeadLetter(string Consumer, IntegrationEvent Event, string Error);

/// <summary>Settings of <see cref="InMemoryMessageBus"/>.</summary>
public sealed class MessageBusOptions
{
    /// <summary>Handling attempts per delivery before it is dead-lettered.</summary>
    public int MaxDeliveryAttempts { get; init; } = 5;
}
