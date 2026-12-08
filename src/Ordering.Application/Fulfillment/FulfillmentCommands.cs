using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Results;

namespace Ordering.Application.Fulfillment;

// The process manager is driven by COMMANDS, so every step goes through the same pipeline as a request from the Api:
// logging, validation, one unit of work, one commit. The integration-event handlers and the timeout job only build a command.

/// <summary>Stock was reserved for the order (message from Inventory).</summary>
public sealed record ApplyStockReservedCommand(Shared.Contracts.Inventory.StockReservedIntegrationEvent Message) : ICommand<Unit>;

/// <summary>Inventory could not reserve (message from Inventory).</summary>
public sealed record ApplyStockReservationFailedCommand(Shared.Contracts.Inventory.StockReservationFailedIntegrationEvent Message) : ICommand<Unit>;

/// <summary>Cancel every order whose reservation answer is overdue. Returns how many were cancelled.</summary>
public sealed record TimeOutOverdueFulfillmentsCommand : ICommand<int>;

public sealed class ApplyStockReservedCommandValidator : IValidator<ApplyStockReservedCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ApplyStockReservedCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.Message.OrderId, "OrderId");
        return checks.Failures;
    }
}

public sealed class ApplyStockReservationFailedCommandValidator : IValidator<ApplyStockReservationFailedCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ApplyStockReservationFailedCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.Message.OrderId, "OrderId");
        return checks.Failures;
    }
}

public sealed class ApplyStockReservedCommandHandler(OrderFulfillmentProcess process)
    : ICommandHandler<ApplyStockReservedCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ApplyStockReservedCommand command, CancellationToken cancellationToken) =>
        (await process.OnStockReservedAsync(command.Message, cancellationToken)).ToUnitResult();
}

public sealed class ApplyStockReservationFailedCommandHandler(OrderFulfillmentProcess process)
    : ICommandHandler<ApplyStockReservationFailedCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ApplyStockReservationFailedCommand command, CancellationToken cancellationToken) =>
        (await process.OnStockReservationFailedAsync(command.Message, cancellationToken)).ToUnitResult();
}

public sealed class TimeOutOverdueFulfillmentsCommandHandler(OrderFulfillmentProcess process, FulfillmentOptions options)
    : ICommandHandler<TimeOutOverdueFulfillmentsCommand, int>
{
    public async Task<Result<int>> HandleAsync(TimeOutOverdueFulfillmentsCommand command, CancellationToken cancellationToken) =>
        Result.Success(await process.TimeOutOverdueAsync(options.ReservationTimeout, options.TimeoutBatchSize, cancellationToken));
}
