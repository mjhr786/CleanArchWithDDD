namespace Inventory.Application.Abstractions;

/// <summary>
/// PORT: the INBOX of this bounded context: "which incoming messages did I already handle?"
/// <para>
/// <see cref="Record"/> does not write anything yet. It remembers the message id, and the unit-of-work adapter saves that row in
/// the SAME transaction as the changes the handler made. Either both exist or neither does: a crash can never leave
/// "handled but not recorded" (which would apply the message twice) or "recorded but not handled" (which would lose it)
/// (docs/07-integration/inbox-idempotency.md).
/// </para>
/// </summary>
public interface IInbox
{
    Task<bool> HasProcessedAsync(Guid messageId, CancellationToken cancellationToken);

    void Record(Guid messageId, string messageType, DateTimeOffset now);
}
