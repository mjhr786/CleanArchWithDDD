using Inventory.Application.Abstractions;
using Inventory.Application.Messaging;
using Inventory.Application.Validation;
using Inventory.Domain.Reservations;
using Inventory.Domain.Results;
using Inventory.Domain.Stock;

namespace Inventory.Application.Stock.Commands;

/// <summary>"Give back whatever is reserved for this order." Returns true when something was actually released.</summary>
public sealed record ReleaseStockForOrderCommand(Guid OrderId) : ICommand<bool>;

public sealed class ReleaseStockForOrderCommandValidator : IValidator<ReleaseStockForOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ReleaseStockForOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));
        return checks.Failures;
    }
}

/// <summary>
/// IDEMPOTENT by construction: no reservation, a failed one, or one already released all answer "nothing to release" and succeed.
/// That is what makes it safe for Ordering to say "cancelled" often (including before the reservation even exists: messages are
/// not ordered) and for the bus to deliver it twice.
/// </summary>
public sealed class ReleaseStockForOrderCommandHandler(
    IStockReservationRepository reservations,
    IStockItemRepository stockItems,
    IClock clock) : ICommandHandler<ReleaseStockForOrderCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(ReleaseStockForOrderCommand command, CancellationToken cancellationToken)
    {
        var reservation = await reservations.GetByIdAsync(new ReservationId(command.OrderId), cancellationToken);
        if (reservation is null || reservation.Status != ReservationStatus.Reserved)
        {
            return Result.Success(false);
        }

        var items = await stockItems.GetManyAsync(reservation.Lines.Select(line => line.Sku).Distinct().ToList(), cancellationToken);
        return Result.Success(StockReservationService.Release(reservation, items, clock.UtcNow));
    }
}
