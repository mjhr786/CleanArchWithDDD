using Inventory.Domain.Abstractions;

namespace Inventory.Application.Messaging;

/// <summary>
/// Reacts to a domain event INSIDE this bounded context (docs/04-application-layer/domain-events-vs-integration-events.md).
/// Zero, one or many handlers per event. Runs INSIDE the command's transaction, just before the commit
/// (see <see cref="DomainEventDispatcher"/> and docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md):
/// its writes are saved atomically with the aggregate change, and if it throws the whole command rolls back.
/// So it may do work that must not be lost (write an outbox row), and it must not call anything that cannot be undone
/// (a broker, an e-mail server).
/// </summary>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}
