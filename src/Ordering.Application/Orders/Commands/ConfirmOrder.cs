using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

public sealed record ConfirmOrderCommand(Guid OrderId) : ICommand<Unit>;

public sealed class ConfirmOrderCommandValidator : IValidator<ConfirmOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ConfirmOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        return checks.Failures;
    }
}

public sealed class ConfirmOrderCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<ConfirmOrderCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ConfirmOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);

        return order is null
            ? Result.Failure<Unit>(ApplicationErrors.OrderNotFound)
            : order.Confirm(clock.UtcNow).ToUnitResult();
    }
}
