using System.Text.Json;
using System.Text.Json.Serialization;
using Shared.Contracts;
using Shared.Contracts.Inventory;

namespace Inventory.Infrastructure.Persistence.Outbox;

/// <summary>
/// Maps the stable CONTRACT NAME stored in the outbox ("StockReserved.v1") to the CLR type and back. Storing
/// <c>Type.FullName</c> instead would make every rename or namespace move of an integration event class break the
/// messages already waiting in the table. A hand-maintained list is the price (a test fails if an event is missing).
/// </summary>
public sealed class OutboxTypeRegistry
{
    /// <summary>Enums are written by NAME: the number of an enum member is an implementation detail that must never reach a stored message.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly Dictionary<string, Type> _byName = [];
    private readonly Dictionary<Type, string> _byType = [];

    public static OutboxTypeRegistry CreateDefault() =>
        // Only the events THIS context produces: Inventory never writes a message that Ordering owns.
        new OutboxTypeRegistry()
            .Register<StockReservedIntegrationEvent>("StockReserved.v1")
            .Register<StockReservationFailedIntegrationEvent>("StockReservationFailed.v1");

    public OutboxTypeRegistry Register<TEvent>(string name)
        where TEvent : IntegrationEvent
    {
        _byName.Add(name, typeof(TEvent));
        _byType.Add(typeof(TEvent), name);
        return this;
    }

    public OutboxMessage ToMessage(IntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (!_byType.TryGetValue(integrationEvent.GetType(), out var name))
        {
            throw new InvalidOperationException($"{integrationEvent.GetType().Name} is not registered in the OutboxTypeRegistry.");
        }

        return new OutboxMessage
        {
            Id = integrationEvent.EventId,
            OccurredOn = integrationEvent.OccurredOn,
            Type = name,
            Payload = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), JsonOptions),
        };
    }

    public IntegrationEvent ToEvent(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!_byName.TryGetValue(message.Type, out var type))
        {
            throw new InvalidOperationException($"Unknown outbox message type '{message.Type}'.");
        }

        return (IntegrationEvent)(JsonSerializer.Deserialize(message.Payload, type, JsonOptions)
            ?? throw new InvalidOperationException($"Outbox message {message.Id} has an empty payload."));
    }
}
