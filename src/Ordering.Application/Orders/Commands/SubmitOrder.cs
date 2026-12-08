using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

public sealed record SubmitOrderCommand(Guid OrderId) : ICommand<Unit>;

public sealed class SubmitOrderCommandValidator : IValidator<SubmitOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(SubmitOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        return checks.Failures;
    }
}

/// <summary>
/// The model of a thin handler: load, one domain call, return. Is the order empty? Does it have an address? Is it over the limit?
/// All answered by <see cref="Order.Submit"/>. The OrderSubmitted event it raises is dispatched later, by the unit-of-work decorator.
/// </summary>
public sealed class SubmitOrderCommandHandler(IOrderRepository orders, IOrderLimitsProvider limits, IClock clock)
    : ICommandHandler<SubmitOrderCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(SubmitOrderCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);

        return order is null
            ? Result.Failure<Unit>(ApplicationErrors.OrderNotFound)
            : order.Submit(limits.Current, clock.UtcNow).ToUnitResult();
    }
}
