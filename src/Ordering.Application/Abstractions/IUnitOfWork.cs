using Ordering.Domain.Results;

namespace Ordering.Application.Abstractions;

/// <summary>
/// PORT: "make everything this request changed permanent, all or nothing".
/// Repositories (see <see cref="Ordering.Domain.Orders.IOrderRepository"/>) only add and load aggregates; they never save.
/// Saving is decided once per command by the unit-of-work decorator (docs/04-application-layer/use-cases-and-handlers.md).
/// The adapter (Infrastructure) wraps whatever change tracking the persistence technology has.
/// <para>
/// What "commit" includes is part of the contract (docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md):
/// the adapter dispatches the domain events of the tracked aggregates to their in-process handlers INSIDE the
/// transaction, so whatever those handlers write (for example an outbox row) is saved atomically with the aggregate change.
/// </para>
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Persists all tracked changes atomically. Expected, recoverable problems (somebody else changed the same data first)
    /// come back as a failed <see cref="Result"/>, never as a persistence-technology exception. Anything else (outage,
    /// bug, a throwing event handler) is an exception, and nothing is saved.
    /// </summary>
    Task<Result> CommitAsync(CancellationToken cancellationToken);
}
