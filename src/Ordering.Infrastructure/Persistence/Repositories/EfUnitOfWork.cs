using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Domain.Results;

namespace Ordering.Infrastructure.Persistence.Repositories;

/// <summary>
/// Adapter: the Application's <see cref="IUnitOfWork"/> port on top of the DbContext. One command = one
/// <c>SaveChangesAsync</c> = one database transaction (the pipeline's unit-of-work decorator calls it exactly once).
/// This is also the border where an EF exception stops: <see cref="DbUpdateConcurrencyException"/> becomes the Application
/// error <see cref="ApplicationErrors.ConcurrencyConflict"/>, so no layer above ever has to know EF exists.
/// </summary>
public sealed class EfUnitOfWork(OrderingDbContext dbContext) : IUnitOfWork
{
    public async Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // What we hold is stale. Forget it, so nothing reuses the half-applied state, and let the caller decide to retry.
            dbContext.ChangeTracker.Clear();
            return Result.Failure(ApplicationErrors.ConcurrencyConflict);
        }
    }
}
