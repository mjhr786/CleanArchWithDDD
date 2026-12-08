using System.Collections.Concurrent;
using Ordering.Application.IntegrationEvents;

namespace Ordering.Infrastructure.Persistence.Outbox;

/// <summary>
/// An in-process bus so the whole flow runs with nothing but the .NET SDK. Subscribers are wrapped in the IDEMPOTENT
/// CONSUMER pattern: each remembers the EventIds it already handled and ignores a repeat. A real consumer keeps that
/// memory in its own database (an "inbox" table) so it survives restarts; here it lives in memory.
/// </summary>
public sealed class InMemoryIntegrationEventBus : IIntegrationEventBus
{
    private readonly List<Subscriber> _subscribers = [];
    private readonly ConcurrentQueue<IIntegrationEvent> _delivered = new();

    /// <summary>Every delivery attempt that reached the bus, duplicates included. Useful in tests to prove at-least-once.</summary>
    public IReadOnlyCollection<IIntegrationEvent> Delivered => _delivered;

    public void Subscribe(string consumerName, Func<IIntegrationEvent, CancellationToken, Task> handler)
    {
        lock (_subscribers)
        {
            _subscribers.Add(new Subscriber(consumerName, handler));
        }
    }

    public async Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _delivered.Enqueue(integrationEvent);

        Subscriber[] subscribers;
        lock (_subscribers)
        {
            subscribers = [.. _subscribers];
        }

        foreach (var subscriber in subscribers)
        {
            await subscriber.HandleOnceAsync(integrationEvent, cancellationToken);
        }
    }

    private sealed class Subscriber(string name, Func<IIntegrationEvent, CancellationToken, Task> handler)
    {
        private readonly ConcurrentDictionary<Guid, bool> _handled = new();

        public string Name { get; } = name;

        public async Task HandleOnceAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            if (!_handled.TryAdd(integrationEvent.EventId, true))
            {
                return;
            }

            try
            {
                await handler(integrationEvent, cancellationToken);
            }
            catch
            {
                // The effect did not happen, so a redelivery must be allowed to try again.
                _handled.TryRemove(integrationEvent.EventId, out _);
                throw;
            }
        }
    }
}
