using Microsoft.EntityFrameworkCore;
using Inventory.Application.Abstractions;

namespace Inventory.Infrastructure.Persistence.Inbox;

/// <summary>
/// Adapter for <see cref="IInbox"/>. <see cref="Record"/> only REMEMBERS the message (in this scope, in memory). The unit of
/// work calls <see cref="AttachPending"/> right before it saves, so the inbox row joins the handler's own changes in ONE
/// transaction. Remembering it here, instead of adding it to the DbContext at once, also survives a retry: after a concurrency
/// conflict the unit of work clears the change tracker, and the pending record is attached again by the next commit.
/// </summary>
public sealed class EfInbox(InventoryDbContext dbContext) : IInbox
{
    private readonly List<InboxMessage> _pending = [];

    public bool HasPending => _pending.Count > 0;

    public Task<bool> HasProcessedAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.InboxMessages.AsNoTracking().AnyAsync(message => message.MessageId == messageId, cancellationToken);

    public void Record(Guid messageId, string messageType, DateTimeOffset now) =>
        _pending.Add(new InboxMessage { MessageId = messageId, Type = messageType, ProcessedOn = now });

    /// <summary>Adds the remembered rows to the DbContext so the next SaveChanges writes them.</summary>
    public void AttachPending()
    {
        foreach (var message in _pending.Where(message => dbContext.Entry(message).State == EntityState.Detached))
        {
            dbContext.InboxMessages.Add(message);
        }
    }

    public void ClearPending() => _pending.Clear();

    /// <summary>After a failed save: is a pending message already in the table? Then somebody else handled it first.</summary>
    public async Task<bool> AnyPendingAlreadyStoredAsync(CancellationToken cancellationToken)
    {
        foreach (var message in _pending)
        {
            if (await dbContext.InboxMessages.AsNoTracking().AnyAsync(stored => stored.MessageId == message.MessageId, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }
}
