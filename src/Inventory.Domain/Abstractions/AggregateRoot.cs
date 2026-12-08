namespace Inventory.Domain.Abstractions;

/// <summary>
/// The single entry point to an aggregate. Everything inside the aggregate is changed
/// through the root, so the root can guarantee the invariants.
/// Collects domain events while the aggregate changes; the Application layer publishes
/// them after the transaction commits.
/// </summary>
public abstract class AggregateRoot<TId> : Entity<TId>, IAggregateRoot
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    /// <summary>Read-only view: callers can look at the events but not edit the list.</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }
}
