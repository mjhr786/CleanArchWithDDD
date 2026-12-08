using Inventory.Application.Abstractions;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging.Decorators;

/// <summary>
/// "One command = one atomic commit". Runs the handler, then commits if it succeeded. Domain events are dispatched by the
/// unit-of-work ADAPTER inside the commit (before the write), so the outbox row and the inbox row are saved with the aggregates.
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
