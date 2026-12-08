using System.Collections.Concurrent;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>The read-side twin of <see cref="CommandDispatcher"/>, with its own (shorter) pipeline.</summary>
public sealed class QueryDispatcher : IQueryDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    private readonly IServiceProvider _services;
    private readonly IReadOnlyList<IQueryDecoratorFactory> _decorators;

    public QueryDispatcher(IServiceProvider services, IReadOnlyList<IQueryDecoratorFactory> decorators)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(decorators);
        _services = services;
        _decorators = decorators;
    }

    public Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var invoker = (Invoker<TResult>)Invokers.GetOrAdd(
            query.GetType(),
            static queryType => Activator.CreateInstance(typeof(Invoker<,>).MakeGenericType(queryType, typeof(TResult)))!);

        return invoker.InvokeAsync(query, _services, _decorators, cancellationToken);
    }

    private abstract class Invoker<TResult>
    {
        public abstract Task<Result<TResult>> InvokeAsync(
            IQuery<TResult> query,
            IServiceProvider services,
            IReadOnlyList<IQueryDecoratorFactory> decorators,
            CancellationToken cancellationToken);
    }

    private sealed class Invoker<TQuery, TResult> : Invoker<TResult>
        where TQuery : IQuery<TResult>
    {
        public override Task<Result<TResult>> InvokeAsync(
            IQuery<TResult> query,
            IServiceProvider services,
            IReadOnlyList<IQueryDecoratorFactory> decorators,
            CancellationToken cancellationToken)
        {
            var handler = services.GetService(typeof(IQueryHandler<TQuery, TResult>)) as IQueryHandler<TQuery, TResult>
                ?? throw new InvalidOperationException(
                    $"No handler is registered for {typeof(TQuery).Name}. Every query needs exactly one IQueryHandler<{typeof(TQuery).Name}, {typeof(TResult).Name}>.");

            for (var i = decorators.Count - 1; i >= 0; i--)
            {
                handler = decorators[i].Decorate(handler);
            }

            return handler.HandleAsync((TQuery)query, cancellationToken);
        }
    }
}
