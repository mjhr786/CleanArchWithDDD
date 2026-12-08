using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Application.Orders.Commands;

/// <summary>
/// Add a product to a draft. Note what is NOT in here: no price, no SKU, no name. The client says WHICH product and HOW MANY;
/// the price comes from the catalog (<see cref="ICatalogPriceProvider"/>) because a client-supplied price is a lie waiting to happen.
/// Returns the new line's id.
/// </summary>
public sealed record AddOrderLineCommand(Guid OrderId, Guid ProductId, int Quantity) : ICommand<Guid>;

public sealed class AddOrderLineCommandValidator : IValidator<AddOrderLineCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(AddOrderLineCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        checks.RequireId(command.ProductId, nameof(command.ProductId));

        // Quantity > 0 is deliberately NOT checked here: it is a business rule (INV-ORD-02), owned by Quantity.Create.
        return checks.Failures;
    }
}

public sealed class AddOrderLineCommandHandler(
    IOrderRepository orders,
    ICatalogPriceProvider catalog,
    IOrderLimitsProvider limits,
    IClock clock) : ICommandHandler<AddOrderLineCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(AddOrderLineCommand command, CancellationToken cancellationToken)
    {
        // Level 2 (application) checks: do the things the request points at exist?
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);
        if (order is null)
        {
            return Result.Failure<Guid>(ApplicationErrors.OrderNotFound);
        }

        var quantity = Quantity.Create(command.Quantity);
        if (quantity.IsFailure)
        {
            return Result.Failure<Guid>(quantity.Error);
        }

        var product = await catalog.FindAsync(new ProductId(command.ProductId), cancellationToken);
        if (product is null)
        {
            return Result.Failure<Guid>(ApplicationErrors.ProductNotFound);
        }

        // Level 3 (domain): every business rule (editable status, duplicate SKU, one currency, order limit) is the aggregate's call.
        var added = order.AddLine(product.ProductId, product.Sku, product.Name, product.UnitPrice, quantity.Value, limits.Current, clock.UtcNow);

        return added.IsFailure
            ? Result.Failure<Guid>(added.Error)
            : Result.Success(added.Value.Value);
    }
}
