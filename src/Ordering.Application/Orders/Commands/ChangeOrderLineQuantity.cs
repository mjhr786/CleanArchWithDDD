using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Application.Orders.Commands;

public sealed record ChangeOrderLineQuantityCommand(Guid OrderId, Guid LineId, int Quantity) : ICommand<Unit>;

public sealed class ChangeOrderLineQuantityCommandValidator : IValidator<ChangeOrderLineQuantityCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ChangeOrderLineQuantityCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        checks.RequireId(command.LineId, nameof(command.LineId));
        return checks.Failures;
    }
}

public sealed class ChangeOrderLineQuantityCommandHandler(IOrderRepository orders, IOrderLimitsProvider limits, IClock clock)
    : ICommandHandler<ChangeOrderLineQuantityCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ChangeOrderLineQuantityCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);
        if (order is null)
        {
            return Result.Failure<Unit>(ApplicationErrors.OrderNotFound);
        }

        var quantity = Quantity.Create(command.Quantity);
        if (quantity.IsFailure)
        {
            return Result.Failure<Unit>(quantity.Error);
        }

        return order.ChangeLineQuantity(new OrderLineId(command.LineId), quantity.Value, limits.Current, clock.UtcNow).ToUnitResult();
    }
}
