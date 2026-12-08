using Ordering.Domain.Abstractions;

namespace Ordering.Application.Messaging;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyList<IDomainEvent> domainEvents, CancellationToken cancellationToken);
}
