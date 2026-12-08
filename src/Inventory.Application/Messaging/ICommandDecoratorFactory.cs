namespace Inventory.Application.Messaging;

/// <summary>
/// Wraps a command handler in one cross-cutting behaviour (logging, validation, unit of work).
/// A factory rather than the decorator itself because a decorator is generic over the command, while the pipeline
/// is a plain list built once. The dispatcher calls <see cref="Decorate{TCommand, TResult}"/> per request.
/// </summary>
public interface ICommandDecoratorFactory
{
    ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult>;
}
