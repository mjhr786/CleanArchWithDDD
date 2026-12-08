using Inventory.Domain.Abstractions;

namespace Inventory.Application.Messaging;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyList<IDomainEvent> domainEvents, CancellationToken cancellationToken);
}
