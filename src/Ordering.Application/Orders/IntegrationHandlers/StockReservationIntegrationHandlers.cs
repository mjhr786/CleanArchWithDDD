using Ordering.Application.Fulfillment;
using Ordering.Application.Messaging;
using Shared.Contracts.Inventory;
using Shared.Messaging;

namespace Ordering.Application.Orders.IntegrationHandlers;

// Integration-event handlers are THIN: translate the message into a command and send it through the normal pipeline.
// All decisions are in OrderFulfillmentProcess; all transactions are the unit-of-work decorator's.

public sealed class StockReservedIntegrationHandler(ICommandDispatcher dispatcher) : IIntegrationEventHandler<StockReservedIntegrationEvent>
{
    public async Task HandleAsync(StockReservedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(new ApplyStockReservedCommand(integrationEvent), cancellationToken)).EnsureHandled(nameof(StockReservedIntegrationHandler));
}

public sealed class StockReservationFailedIntegrationHandler(ICommandDispatcher dispatcher) : IIntegrationEventHandler<StockReservationFailedIntegrationEvent>
{
    public async Task HandleAsync(StockReservationFailedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(new ApplyStockReservationFailedCommand(integrationEvent), cancellationToken)).EnsureHandled(nameof(StockReservationFailedIntegrationHandler));
}
