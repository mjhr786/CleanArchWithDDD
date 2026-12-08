namespace Ordering.Application.Orders.Dtos;

/// <summary>
/// An order as a client sees it: primitives only (Guid, string, decimal, int), no domain types. This is the contract.
/// If the Domain model is refactored, this record does not have to change, and vice versa.
/// </summary>
public sealed record OrderDto(
    Guid Id,
    Guid CustomerId,
    string Status,
    string? Currency,
    decimal Total,
    ShippingAddressDto? ShippingAddress,
    string? CancellationReason,
    IReadOnlyList<OrderLineDto> Lines);

public sealed record OrderLineDto(
    Guid LineId,
    Guid ProductId,
    string Sku,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

public sealed record ShippingAddressDto(
    string Recipient,
    string Line1,
    string? Line2,
    string City,
    string PostalCode,
    string CountryCode);
