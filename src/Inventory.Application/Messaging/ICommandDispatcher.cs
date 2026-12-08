using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

/// <summary>The single door into the write side. The Api depends on this, never on individual handlers.</summary>
public interface ICommandDispatcher
{
    Task<Result<TResult>> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken);
}
