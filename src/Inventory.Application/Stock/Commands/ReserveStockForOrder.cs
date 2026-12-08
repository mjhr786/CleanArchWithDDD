using Inventory.Application.Abstractions;
using Inventory.Application.Messaging;
using Inventory.Application.Stock.Dtos;
using Inventory.Application.Validation;
using Inventory.Domain.Reservations;
using Inventory.Domain.Results;
using Inventory.Domain.Stock;

namespace Inventory.Application.Stock.Commands;

public sealed record ReserveLine(string Sku, int Quantity);

/// <summary>"Reserve these quantities for this order, all of them or none."</summary>
public sealed record ReserveStockForOrderCommand(Guid OrderId, IReadOnlyList<ReserveLine> Lines) : ICommand<ReservationOutcomeDto>;

public sealed class ReserveStockForOrderCommandValidator : IValidator<ReserveStockForOrderCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(ReserveStockForOrderCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));

        if (command.Lines is null || command.Lines.Count == 0)
        {
            checks.Fail(nameof(command.Lines), "must contain at least one line.");
            return checks.Failures;
        }

        for (var i = 0; i < command.Lines.Count; i++)
        {
            checks.RequireText(command.Lines[i].Sku, $"Lines[{i}].Sku", 32);
            checks.RequireInRange(command.Lines[i].Quantity, $"Lines[{i}].Quantity", 1, 1_000_000);
        }

        return checks.Failures;
    }
}

/// <summary>
/// Orchestrates: look for an earlier answer, load the stock items, ask the domain service, store the record. It decides nothing.
/// <para>
/// A failed reservation is a SUCCESSFUL command: "not enough stock" is a normal business answer that must be stored and
/// announced (StockReservationFailed), not an error to roll back. That is why the result is a <see cref="ReservationOutcomeDto"/>
/// and not a failed <see cref="Result"/>.
/// </para>
/// </summary>
public sealed class ReserveStockForOrderCommandHandler(
    IStockReservationRepository reservations,
    IStockItemRepository stockItems,
    IClock clock) : ICommandHandler<ReserveStockForOrderCommand, ReservationOutcomeDto>
{
    public async Task<Result<ReservationOutcomeDto>> HandleAsync(ReserveStockForOrderCommand command, CancellationToken cancellationToken)
    {
        var id = new ReservationId(command.OrderId);

        // INV-INV-07: one reservation per order. A repeated request (even with a new message id) gets the FIRST answer.
        var existing = await reservations.GetByIdAsync(id, cancellationToken);
        if (existing is not null)
        {
            return Result.Success(ToOutcome(existing));
        }

        var requested = new List<(Sku, Quantity)>();
        foreach (var line in command.Lines)
        {
            var sku = Sku.Create(line.Sku);
            var quantity = Quantity.Create(line.Quantity);
            if (sku.IsFailure || quantity.IsFailure)
            {
                return Result.Failure<ReservationOutcomeDto>(sku.IsFailure ? sku.Error : quantity.Error);
            }

            requested.Add((sku.Value, quantity.Value));
        }

        var items = await stockItems.GetManyAsync(requested.Select(line => line.Item1).Distinct().ToList(), cancellationToken);
        var reservation = StockReservationService.Reserve(id, requested, items, clock.UtcNow);
        reservations.Add(reservation);

        return Result.Success(ToOutcome(reservation));
    }

    private static ReservationOutcomeDto ToOutcome(StockReservation reservation) =>
        new(
            reservation.Id.Value,
            reservation.Status.ToString(),
            reservation.Failure == ReservationFailure.None ? null : reservation.Failure.ToString(),
            reservation.FailedSku?.Value);
}
