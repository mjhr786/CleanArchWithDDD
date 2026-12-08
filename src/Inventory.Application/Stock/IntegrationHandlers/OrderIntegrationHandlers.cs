using Inventory.Application.Messaging;
using Inventory.Application.Stock.Commands;
using Shared.Contracts.Ordering;
using Shared.Messaging;

namespace Inventory.Application.Stock.IntegrationHandlers;

// Integration-event handlers are THIN: translate the message into a command and send it through the normal pipeline
// (logging, validation, retry, ONE unit of work that also records the inbox row).

/// <summary>Ordering submitted an order: reserve its stock.</summary>
public sealed class OrderSubmittedIntegrationHandler(ICommandDispatcher dispatcher) : IIntegrationEventHandler<OrderSubmittedIntegrationEvent>
{
    public async Task HandleAsync(OrderSubmittedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(
            new ReserveStockForOrderCommand(
                integrationEvent.OrderId,
                integrationEvent.Lines.Select(line => new ReserveLine(line.Sku, line.Quantity)).ToList()),
            cancellationToken)).EnsureHandled(nameof(OrderSubmittedIntegrationHandler));
}

/// <summary>Ordering cancelled an order: give its stock back (a no-op when nothing is held).</summary>
public sealed class OrderCancelledIntegrationHandler(ICommandDispatcher dispatcher) : IIntegrationEventHandler<OrderCancelledIntegrationEvent>
{
    public async Task HandleAsync(OrderCancelledIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(new ReleaseStockForOrderCommand(integrationEvent.OrderId), cancellationToken))
            .EnsureHandled(nameof(OrderCancelledIntegrationHandler));
}
