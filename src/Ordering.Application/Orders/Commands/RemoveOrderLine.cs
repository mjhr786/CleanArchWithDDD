using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

public sealed record RemoveOrderLineCommand(Guid OrderId, Guid LineId) : ICommand<Unit>;

public sealed class RemoveOrderLineCommandValidator : IValidator<RemoveOrderLineCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(RemoveOrderLineCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        checks.RequireId(command.LineId, nameof(command.LineId));
        return checks.Failures;
    }
}

public sealed class RemoveOrderLineCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<RemoveOrderLineCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveOrderLineCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);

        return order is null
            ? Result.Failure<Unit>(ApplicationErrors.OrderNotFound)
            : order.RemoveLine(new OrderLineId(command.LineId), clock.UtcNow).ToUnitResult();
    }
}
