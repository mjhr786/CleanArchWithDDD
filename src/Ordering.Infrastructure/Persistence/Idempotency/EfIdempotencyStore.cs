using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions;

namespace Ordering.Infrastructure.Persistence.Idempotency;

/// <summary>
/// Adapter for <see cref="IIdempotencyStore"/>. Plain EF Core, nothing SQLite-specific: the race is settled by the primary key
/// (a unique constraint exists in every relational database), and "was that failure a duplicate?" is answered by asking the
/// table, not by parsing a provider error code.
/// </summary>
public sealed class EfIdempotencyStore(OrderingDbContext dbContext, IdempotencyOptions options, IClock clock) : IIdempotencyStore
{
    public async Task<IdempotencyBegin> BeginAsync(string key, string requestHash, CancellationToken cancellationToken)
    {
        // At most two rounds: the second only happens after taking over an abandoned claim.
        for (var round = 0; round < 2; round++)
        {
            Exception? insertFailure = null;
            try
            {
                dbContext.IdempotencyKeys.Add(new IdempotencyRecord { Key = key, RequestHash = requestHash, CreatedOn = clock.UtcNow });
                await dbContext.SaveChangesAsync(cancellationToken);
                return new IdempotencyBegin(IdempotencyOutcome.Started);
            }
            catch (DbUpdateException exception)
            {
                insertFailure = exception;
                dbContext.ChangeTracker.Clear();
            }

            var existing = await dbContext.IdempotencyKeys.AsNoTracking()
                .SingleOrDefaultAsync(record => record.Key == key, cancellationToken);
            if (existing is null)
            {
                // The insert failed for another reason (database down, ...). That is a real error, not a duplicate.
                throw new InvalidOperationException("Could not claim the idempotency key.", insertFailure);
            }

            if (existing.RequestHash != requestHash)
            {
                return new IdempotencyBegin(IdempotencyOutcome.KeyReuse);
            }

            if (existing.CompletedOn is not null)
            {
                return new IdempotencyBegin(
                    IdempotencyOutcome.Replay,
                    new StoredResponse(existing.ResponseStatus ?? 0, existing.ResponseContentType, existing.ResponseBody, existing.ResponseLocation));
            }

            if (existing.CreatedOn > clock.UtcNow - options.InProgressTimeout)
            {
                return new IdempotencyBegin(IdempotencyOutcome.InProgress);
            }

            // Abandoned claim: delete exactly that claim (still unfinished, same CreatedOn) and race for the key again.
            var created = existing.CreatedOn;
            var removed = await dbContext.IdempotencyKeys
                .Where(record => record.Key == key && record.CompletedOn == null && record.CreatedOn == created)
                .ExecuteDeleteAsync(cancellationToken);
            if (removed == 0)
            {
                return new IdempotencyBegin(IdempotencyOutcome.InProgress);
            }
        }

        return new IdempotencyBegin(IdempotencyOutcome.InProgress);
    }

    public async Task CompleteAsync(string key, StoredResponse response, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        // ExecuteUpdate talks to the table directly: it does not touch the change tracker or run the domain-event pipeline.
        await dbContext.IdempotencyKeys
            .Where(record => record.Key == key)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(record => record.CompletedOn, now)
                    .SetProperty(record => record.ResponseStatus, response.StatusCode)
                    .SetProperty(record => record.ResponseContentType, response.ContentType)
                    .SetProperty(record => record.ResponseBody, response.Body)
                    .SetProperty(record => record.ResponseLocation, response.Location),
                cancellationToken);
    }

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken) =>
        await dbContext.IdempotencyKeys
            .Where(record => record.Key == key && record.CompletedOn == null)
            .ExecuteDeleteAsync(cancellationToken);
}
