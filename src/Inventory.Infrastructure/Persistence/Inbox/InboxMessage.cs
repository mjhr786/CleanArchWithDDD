namespace Inventory.Infrastructure.Persistence.Inbox;

/// <summary>
/// One row of the INBOX: "this message id was handled". The id is the PRIMARY KEY, so the database itself refuses a second
/// row for the same message, even if two consumers race (docs/07-integration/inbox-idempotency.md).
/// A persistence record, not a domain object.
/// </summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; set; }

    public string Type { get; set; } = string.Empty;

    public DateTimeOffset ProcessedOn { get; set; }
}
