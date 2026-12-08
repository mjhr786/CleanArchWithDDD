namespace Inventory.Application.Messaging;

/// <summary>
/// Per-message facts that flow through ONE unit of work without being part of any command: today only the correlation id of
/// the conversation. The inbox decorator sets it from the incoming message; the domain-event handlers copy it into the
/// integration events they publish, so a reply carries the same correlation id as the request that caused it.
/// A scoped value (one per message), never shared between messages.
/// </summary>
public sealed class MessageContext
{
    public Guid CorrelationId { get; set; } = Guid.NewGuid();
}
