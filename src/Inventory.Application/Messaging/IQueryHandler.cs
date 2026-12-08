using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>Answers one query from the read model (<see cref="Abstractions.IStockReadRepository"/>).</summary>
public interface IQueryHandler<in TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    Task<Result<TResult>> HandleAsync(TQuery query, CancellationToken cancellationToken);
}
