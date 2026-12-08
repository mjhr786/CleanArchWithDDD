using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>
/// Executes one use case. A handler ORCHESTRATES (load, call the domain, hand back a result) and never DECIDES:
/// business rules live in the aggregate (docs/04-application-layer/use-cases-and-handlers.md).
/// Expected failures come back as a failed <see cref="Result{T}"/>; exceptions mean bugs or outages.
/// </summary>
public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken);
}
