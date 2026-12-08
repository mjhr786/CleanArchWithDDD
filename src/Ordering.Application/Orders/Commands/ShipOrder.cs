using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

public sealed record ShipOrderCommand(Guid OrderId) : ICommand<Unit>;

public sealed class ShipOrderCommandValidator : IValidator<ShipOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ShipOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        return checks.Failures;
    }
}

public sealed class ShipOrderCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<ShipOrderCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ShipOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);

        return order is null
            ? Result.Failure<Unit>(ApplicationErrors.OrderNotFound)
            : order.Ship(clock.UtcNow).ToUnitResult();
    }
}
