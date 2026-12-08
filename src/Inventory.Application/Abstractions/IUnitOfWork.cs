using Inventory.Domain.Results;

namespace Inventory.Application.Abstractions;

/// <summary>
/// PORT: "make everything this command changed permanent, all or nothing". Same contract as Ordering's unit of work: the adapter
/// dispatches the domain events of the tracked aggregates INSIDE the transaction (so the outbox row is saved with them), and
/// reports recoverable problems (<see cref="Errors.ApplicationErrors.ConcurrencyConflict"/>, a duplicate message) as a failed
/// <see cref="Result"/>, never as a persistence exception.
/// </summary>
public interface IUnitOfWork
{
    Task<Result> CommitAsync(CancellationToken cancellationToken);
}
