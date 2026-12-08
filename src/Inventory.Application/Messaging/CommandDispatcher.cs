using System.Collections.Concurrent;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>
/// Finds the handler for a command, wraps it in the decorators, runs it. That is all "MediatR" does for commands,
/// and the whole mechanism fits on this page (docs/08-decision-records/adr-0007-explicit-dispatcher-and-decorator-pipeline.md).
/// </summary>
/// <remarks>
/// The one trick: the caller knows only <c>ICommand&lt;TResult&gt;</c>, but the handler is registered as
/// <c>ICommandHandler&lt;TheRealCommand, TResult&gt;</c>. A small generic "invoker" per command type bridges the two;
/// it is created once by reflection and cached.
/// </remarks>
public sealed class CommandDispatcher : ICommandDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    private readonly IServiceProvider _services;
    private readonly IReadOnlyList<ICommandDecoratorFactory> _decorators;

    /// <param name="services">Where handlers come from (the container in production, a fake in unit tests).</param>
    /// <param name="decorators">
    /// The pipeline, OUTERMOST FIRST: the first factory in the list wraps everything after it.
    /// See <see cref="Pipelines.ForCommands"/> for the order used in production and why.
    /// </param>
    public CommandDispatcher(IServiceProvider services, IReadOnlyList<ICommandDecoratorFactory> decorators)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(decorators);
        _services = services;
        _decorators = decorators;
    }

    public Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var invoker = (Invoker<TResult>)Invokers.GetOrAdd(
            command.GetType(),
            static commandType => Activator.CreateInstance(typeof(Invoker<,>).MakeGenericType(commandType, typeof(TResult)))!);

        return invoker.InvokeAsync(command, _services, _decorators, cancellationToken);
    }

    private abstract class Invoker<TResult>
    {
        public abstract Task<Result<TResult>> InvokeAsync(
            ICommand<TResult> command,
            IServiceProvider services,
            IReadOnlyList<ICommandDecoratorFactory> decorators,
            CancellationToken cancellationToken);
    }

    private sealed class Invoker<TCommand, TResult> : Invoker<TResult>
        where TCommand : ICommand<TResult>
    {
        public override Task<Result<TResult>> InvokeAsync(
            ICommand<TResult> command,
            IServiceProvider services,
            IReadOnlyList<ICommandDecoratorFactory> decorators,
            CancellationToken cancellationToken)
        {
            var handler = services.GetService(typeof(ICommandHandler<TCommand, TResult>)) as ICommandHandler<TCommand, TResult>
                ?? throw new InvalidOperationException(
                    $"No handler is registered for {typeof(TCommand).Name}. Every command needs exactly one ICommandHandler<{typeof(TCommand).Name}, {typeof(TResult).Name}>.");

            // Wrap from the innermost decorator outwards, so decorators[0] ends up OUTERMOST.
            for (var i = decorators.Count - 1; i >= 0; i--)
            {
                handler = decorators[i].Decorate(handler);
            }

            return handler.HandleAsync((TCommand)command, cancellationToken);
        }
    }
}
