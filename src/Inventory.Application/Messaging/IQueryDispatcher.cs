using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>The single door into the read side. A separate interface from commands on purpose: different pipeline, different rules.</summary>
public interface IQueryDispatcher
{
    Task<Result<TResult>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken);
}
