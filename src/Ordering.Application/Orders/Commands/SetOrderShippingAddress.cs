using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Validation;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Commands;

/// <summary>
/// Not in the original command list, but required: INV-ORD-10 demands an address before Submit, so without a command
/// to set it no order could ever be submitted.
/// </summary>
public sealed record SetOrderShippingAddressCommand(
    Guid OrderId,
    string Recipient,
    string Line1,
    string? Line2,
    string City,
    string PostalCode,
    string CountryCode) : ICommand<Unit>;

public sealed class SetOrderShippingAddressCommandValidator : IValidator<SetOrderShippingAddressCommand>
{
    private const int PayloadLimit = 500;

    public IReadOnlyList<ValidationFailure> Validate(SetOrderShippingAddressCommand command)
    {
        var checks = new InputChecks();
        checks.RequireId(command.OrderId, nameof(command.OrderId));

        // Only a guard against absurd payloads. "Required", "100 characters" and "two-letter country" are rules of the
        // ShippingAddress value object (level 3); repeating them here would mean two places to change.
        checks.LimitLength(command.Recipient, nameof(command.Recipient), PayloadLimit);
        checks.LimitLength(command.Line1, nameof(command.Line1), PayloadLimit);
        checks.LimitLength(command.Line2, nameof(command.Line2), PayloadLimit);
        checks.LimitLength(command.City, nameof(command.City), PayloadLimit);
        checks.LimitLength(command.PostalCode, nameof(command.PostalCode), PayloadLimit);
        checks.LimitLength(command.CountryCode, nameof(command.CountryCode), PayloadLimit);
        return checks.Failures;
    }
}

public sealed class SetOrderShippingAddressCommandHandler(IOrderRepository orders, IClock clock)
    : ICommandHandler<SetOrderShippingAddressCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(SetOrderShippingAddressCommand command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(new OrderId(command.OrderId), cancellationToken);
        if (order is null)
        {
            return Result.Failure<Unit>(ApplicationErrors.OrderNotFound);
        }

        // Inbound mapping: primitives from the command become a domain value object. The value object validates itself.
        var address = ShippingAddress.Create(command.Recipient, command.Line1, command.Line2, command.City, command.PostalCode, command.CountryCode);
        if (address.IsFailure)
        {
            return Result.Failure<Unit>(address.Error);
        }

        return order.SetShippingAddress(address.Value, clock.UtcNow).ToUnitResult();
    }
}
