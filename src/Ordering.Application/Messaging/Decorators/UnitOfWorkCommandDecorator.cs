using Ordering.Application.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Application.Messaging.Decorators;

/// <summary>
/// "One command = one atomic commit". Runs the handler; if it succeeded, commits. Handlers never call Save.
/// <list type="bullet">
/// <item>Failed result: nothing is committed. Aggregates reject changes atomically, and the request's scope
/// (with its tracked aggregates) is discarded.</item>
/// <item>Exception from the handler or the commit: propagates, nothing is saved.</item>
/// <item>Failed commit result (for example <see cref="Errors.ApplicationErrors.ConcurrencyConflict"/>): returned to the caller
/// as the command's failure.</item>
/// <item>Domain events are NOT dispatched here. The unit-of-work adapter dispatches them inside the transaction, so the
/// handlers' writes commit or roll back together with the aggregate
/// (docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md).</item>
/// </list>
/// Queries never get this decorator: they change nothing.
/// </summary>
public sealed class UnitOfWorkCommandDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    IUnitOfWork unitOfWork) : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        var result = await inner.HandleAsync(command, cancellationToken);
        if (result.IsFailure)
        {
            return result;
        }

        var commit = await unitOfWork.CommitAsync(cancellationToken);
        return commit.IsFailure ? Result.Failure<TResult>(commit.Error) : result;
    }
}

public sealed class UnitOfWorkCommandDecoratorFactory(IUnitOfWork unitOfWork) : ICommandDecoratorFactory
{
    public ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult> =>
        new UnitOfWorkCommandDecorator<TCommand, TResult>(inner, unitOfWork);
}
