namespace Inventory.Domain.Abstractions;

/// <summary>
/// The non-generic face of every aggregate root. <see cref="AggregateRoot{TId}"/> is generic over its id type, so code that
/// has to treat ALL roots alike (the unit of work collecting domain events, whatever the root's id type is) needs one
/// type to ask. It exposes exactly what that code needs and nothing that would let it change the aggregate's state.
/// </summary>
public interface IAggregateRoot
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void ClearDomainEvents();
}
