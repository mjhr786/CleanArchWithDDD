using Ordering.Application.Abstractions;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

/// <summary>Start a new empty draft for a customer. Returns the new order's id.</summary>
public sealed record CreateDraftOrderCommand(Guid CustomerId) : ICommand<Guid>;

public sealed class CreateDraftOrderCommandValidator : IValidator<CreateDraftOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(CreateDraftOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.CustomerId, nameof(command.CustomerId));
        return checks.Failures;
    }
}

public sealed class CreateDraftOrderCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<CreateDraftOrderCommand, Guid>
{
    public Task<Result<Guid>> HandleAsync(CreateDraftOrderCommand command, CancellationToken cancellationToken)
    {
        // The id is created here, on the way in, so the caller can be told where the new order lives.
        var order = Order.StartDraft(OrderId.New(), new CustomerId(command.CustomerId), clock.UtcNow);
        orders.Add(order);

        // Nothing is saved yet: the unit-of-work decorator commits after this returns.
        return Task.FromResult(Result.Success(order.Id.Value));
    }
}
