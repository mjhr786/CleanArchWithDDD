using Inventory.Application.Abstractions;
using Inventory.Application.Messaging;
using Inventory.Application.Validation;
using Inventory.Domain.Results;
using Inventory.Domain.Stock;

namespace Inventory.Application.Stock.Commands;

/// <summary>"New units arrived." Returns the new units on hand. An SKU Inventory has never stocked is created on first replenishment.</summary>
public sealed record ReplenishStockCommand(string Sku, int Quantity) : ICommand<int>;

public sealed class ReplenishStockCommandValidator : IValidator<ReplenishStockCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ReplenishStockCommand command)
    {
        var checks = new InputChecks();
        checks.RequireText(command.Sku, nameof(command.Sku), 32);
        checks.RequireInRange(command.Quantity, nameof(command.Quantity), 1, 1_000_000);
        return checks.Failures;
    }
}

public sealed class ReplenishStockCommandHandler(IStockItemRepository stockItems, IClock clock)
    : ICommandHandler<ReplenishStockCommand, int>
{
    public async Task<Result<int>> HandleAsync(ReplenishStockCommand command, CancellationToken cancellationToken)
    {
        var sku = Sku.Create(command.Sku);
        var quantity = Quantity.Create(command.Quantity);
        if (sku.IsFailure || quantity.IsFailure)
        {
            return Result.Failure<int>(sku.IsFailure ? sku.Error : quantity.Error);
        }

        var item = await stockItems.GetByIdAsync(sku.Value, cancellationToken);
        if (item is null)
        {
            item = StockItem.Create(sku.Value, onHand: 0).Value;
            stockItems.Add(item);
        }

        var replenished = item.Replenish(quantity.Value, clock.UtcNow);
        return replenished.IsFailure ? Result.Failure<int>(replenished.Error) : Result.Success(item.OnHand);
    }
}
