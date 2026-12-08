using System.Collections.Concurrent;
using Inventory.Domain.Abstractions;

namespace Inventory.Application.Messaging;

/// <summary>
/// Hands each domain event to every <see cref="IDomainEventHandler{TEvent}"/> registered for its type, in order.
/// The same generic-invoker trick as <see cref="CommandDispatcher"/>, because the event's type is only known at run time.
/// <para>
/// It is called by the unit-of-work adapter BEFORE the commit, inside the transaction. A handler that throws therefore
/// propagates: the whole command rolls back, aggregate change and the handlers' own writes together. That is the point:
/// nothing is announced for a change that was not saved, and nothing is saved without its announcement
/// (docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md).
/// </para>
/// </summary>
public sealed class DomainEventDispatcher(IServiceProvider services) : IDomainEventDispatcher
{
    private static readonly ConcurrentDictionary<Type, EventInvoker> Invokers = new();

    public async Task DispatchAsync(IReadOnlyList<IDomainEvent> domainEvents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        foreach (var domainEvent in domainEvents)
        {
            var invoker = Invokers.GetOrAdd(
                domainEvent.GetType(),
                static eventType => (EventInvoker)Activator.CreateInstance(typeof(EventInvoker<>).MakeGenericType(eventType))!);

            await invoker.InvokeAsync(domainEvent, services, cancellationToken);
        }
    }

    private abstract class EventInvoker
    {
        public abstract Task InvokeAsync(IDomainEvent domainEvent, IServiceProvider services, CancellationToken cancellationToken);
    }

    private sealed class EventInvoker<TEvent> : EventInvoker
        where TEvent : IDomainEvent
    {
        public override async Task InvokeAsync(IDomainEvent domainEvent, IServiceProvider services, CancellationToken cancellationToken)
        {
            foreach (var handler in services.GetAll<IDomainEventHandler<TEvent>>())
            {
                await handler.HandleAsync((TEvent)domainEvent, cancellationToken);
            }
        }
    }
}
