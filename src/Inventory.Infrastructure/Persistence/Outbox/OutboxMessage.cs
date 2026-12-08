namespace Inventory.Infrastructure.Persistence.Outbox;

/// <summary>
/// One row of the transactional outbox: an integration event waiting to be delivered
/// (docs/05-infrastructure/outbox-pattern.md). This is a persistence record, not a domain object, so it has plain
/// settable properties.
/// </summary>
public sealed class OutboxMessage
{
    /// <summary>The integration event's own EventId, so writing the same event twice is a primary-key violation, not a duplicate.</summary>
    public Guid Id { get; set; }

    public DateTimeOffset OccurredOn { get; set; }

    /// <summary>A stable contract name such as "OrderSubmitted.v1", never a CLR type name (see <see cref="OutboxTypeRegistry"/>).</summary>
    public string Type { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    /// <summary>Null until the message was handed to the bus successfully.</summary>
    public DateTimeOffset? ProcessedOn { get; set; }

    public string? Error { get; set; }

    public int RetryCount { get; set; }
}
