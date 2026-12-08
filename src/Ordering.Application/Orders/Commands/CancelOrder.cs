using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

public sealed record CancelOrderCommand(Guid OrderId, string? Reason) : ICommand<Unit>;

public sealed class CancelOrderCommandValidator : IValidator<CancelOrderCommand>
{
    private const int PayloadLimit = 1000;

    public IReadOnlyList<ValidationFailure> Validate(CancelOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));

        // "A reason is required" and "at most 200 characters" belong to CancellationReason (INV-ORD-07). Here: payload guard only.
        checks.LimitLength(command.Reason, nameof(command.Reason), PayloadLimit);
        return checks.Failures;
    }
}

public sealed class CancelOrderCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<CancelOrderCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);

        return order is null
            ? Result.Failure<Unit>(ApplicationErrors.OrderNotFound)
            : order.Cancel(command.Reason, clock.UtcNow).ToUnitResult();
    }
}
