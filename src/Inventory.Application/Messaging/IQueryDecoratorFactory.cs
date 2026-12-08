namespace Inventory.Application.Messaging;

/// <summary>The query-side twin of <see cref="ICommandDecoratorFactory"/>. Queries get no unit of work.</summary>
public interface IQueryDecoratorFactory
{
    IQueryHandler<TQuery, TResult> Decorate<TQuery, TResult>(IQueryHandler<TQuery, TResult> inner)
        where TQuery : IQuery<TResult>;
}
