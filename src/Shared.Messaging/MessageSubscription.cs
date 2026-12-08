using Shared.Contracts;

namespace Shared.Messaging;

/// <summary>
/// "Consumer X wants events of type T, and this is how to hand one over." Each bounded context registers its own
/// subscriptions; the bus knows nothing about contexts. The handler is a plain delegate so this project needs no DI container:
/// the consumer's Infrastructure builds the delegate (open a scope, resolve the handler, run it).
/// A real broker adapter would turn each subscription into a queue binding.
/// </summary>
public sealed class MessageSubscription
{
    public MessageSubscription(string consumer, Type eventType, Func<IntegrationEvent, CancellationToken, Task> handle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(consumer);
        ArgumentNullException.ThrowIfNull(eventType);
        ArgumentNullException.ThrowIfNull(handle);
        Consumer = consumer;
        EventType = eventType;
        Handle = handle;
    }

    /// <summary>A name such as "inventory", used in logs and in the dead-letter list.</summary>
    public string Consumer { get; }

    public Type EventType { get; }

    public Func<IntegrationEvent, CancellationToken, Task> Handle { get; }

    public static MessageSubscription For<TEvent>(string consumer, Func<TEvent, CancellationToken, Task> handler)
        where TEvent : IntegrationEvent =>
        new(consumer, typeof(TEvent), (message, cancellationToken) => handler((TEvent)message, cancellationToken));
}
