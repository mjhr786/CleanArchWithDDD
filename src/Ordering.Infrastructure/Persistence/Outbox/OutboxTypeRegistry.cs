using System.Text.Json;
using Ordering.Application.IntegrationEvents;

namespace Ordering.Infrastructure.Persistence.Outbox;

/// <summary>
/// Maps the stable CONTRACT NAME stored in the outbox ("OrderSubmitted.v1") to the CLR type and back. Storing
/// <c>Type.FullName</c> instead would make every rename or namespace move of an integration event class break the
/// messages already waiting in the table. A hand-maintained list is the price (a test fails if an event is missing).
/// </summary>
public sealed class OutboxTypeRegistry
{
    private readonly Dictionary<string, Type> _byName = [];
    private readonly Dictionary<Type, string> _byType = [];

    public static OutboxTypeRegistry CreateDefault() =>
        new OutboxTypeRegistry()
            .Register<OrderSubmittedIntegrationEvent>("OrderSubmitted.v1")
            .Register<OrderCancelledIntegrationEvent>("OrderCancelled.v1");

    public OutboxTypeRegistry Register<TEvent>(string name)
        where TEvent : IIntegrationEvent
    {
        _byName.Add(name, typeof(TEvent));
        _byType.Add(typeof(TEvent), name);
        return this;
    }

    public OutboxMessage ToMessage(IIntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!_byType.TryGetValue(integrationEvent.GetType(), out var name))
        {
            throw new InvalidOperationException($"{integrationEvent.GetType().Name} is not registered in the OutboxTypeRegistry.");
        }

        return new OutboxMessage
        {
            Id = integrationEvent.EventId,
            OccurredOn = integrationEvent.OccurredAt,
            Type = name,
            Payload = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType()),
        };
    }

    public IIntegrationEvent ToEvent(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!_byName.TryGetValue(message.Type, out var type))
        {
            throw new InvalidOperationException($"Unknown outbox message type '{message.Type}'.");
        }

        return (IIntegrationEvent)(JsonSerializer.Deserialize(message.Payload, type)
            ?? throw new InvalidOperationException($"Outbox message {message.Id} has an empty payload."));
    }
}
