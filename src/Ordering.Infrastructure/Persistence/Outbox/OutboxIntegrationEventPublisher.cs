using Ordering.Application.Abstractions;
using Ordering.Application.IntegrationEvents;

namespace Ordering.Infrastructure.Persistence.Outbox;

/// <summary>
/// The adapter behind <see cref="IIntegrationEventPublisher"/>. It does NOT talk to a broker. It adds a row to the outbox
/// table through the SAME DbContext the command is using and does not save: the row is written by the unit of work's single
/// <c>SaveChangesAsync</c>, in the same transaction as the aggregate change. Either both exist or neither does. A separate
/// process (<see cref="OutboxProcessor"/>) delivers the rows afterwards (docs/05-infrastructure/outbox-pattern.md).
/// </summary>
public sealed class OutboxIntegrationEventPublisher(OrderingDbContext dbContext, OutboxTypeRegistry registry) : IIntegrationEventPublisher
{
    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        dbContext.OutboxMessages.Add(registry.ToMessage(integrationEvent));
        return Task.CompletedTask;
    }
}
