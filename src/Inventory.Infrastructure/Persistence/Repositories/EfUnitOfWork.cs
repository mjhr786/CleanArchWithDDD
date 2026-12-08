using Microsoft.EntityFrameworkCore;
using Inventory.Application.Abstractions;
using Inventory.Application.Errors;
using Inventory.Domain.Results;
using Inventory.Infrastructure.Persistence.Inbox;

namespace Inventory.Infrastructure.Persistence.Repositories;

/// <summary>
/// Adapter: the Application's <see cref="IUnitOfWork"/> port on top of the DbContext. One command = one
/// <c>SaveChangesAsync</c> = one database transaction (the pipeline's unit-of-work decorator calls it exactly once).
/// This is also the border where an EF exception stops: <see cref="DbUpdateConcurrencyException"/> becomes the Application
/// error <see cref="ApplicationErrors.ConcurrencyConflict"/>, so no layer above ever has to know EF exists.
/// </summary>
public sealed class EfUnitOfWork(InventoryDbContext dbContext, EfInbox inbox) : IUnitOfWork
{
    public async Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            // The inbox row (if this command handles a message) is saved in the SAME transaction as the changes.
            inbox.AttachPending();
            await dbContext.SaveChangesAsync(cancellationToken);
            inbox.ClearPending();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // What we hold is stale. Forget it, so nothing reuses the half-applied state, and let the caller decide to retry.
            dbContext.ChangeTracker.Clear();
            return Result.Failure(ApplicationErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException) when (inbox.HasPending)
        {
            // Not an EF concurrency conflict, but a failed write while an inbox row was pending. If that row is now in the table,
            // another consumer handled the same message first and the PRIMARY KEY stopped us: the whole transaction (including
            // our business changes) rolled back, which is exactly right. Asking the table, instead of parsing a provider error
            // code, keeps this adapter provider-neutral. Any other cause is a real failure and propagates.
            dbContext.ChangeTracker.Clear();
            if (await inbox.AnyPendingAlreadyStoredAsync(cancellationToken))
            {
                inbox.ClearPending();
                return Result.Failure(ApplicationErrors.DuplicateMessage);
            }

            throw;
        }
    }
}
