namespace Ordering.Api.Contracts;

// RESPONSE contracts: what a client receives. Separate from the Application DTOs on purpose, so the public JSON
// can be versioned independently of the internal read model (see OrderMappings for the manual mapping).

public sealed record CreateOrderResponse(Guid OrderId);

public sealed record AddOrderLineResponse(Guid LineId);

public sealed record OrderResponse(
    Guid Id,
    Guid CustomerId,
    string Status,
    string? Currency,
    decimal Total,
    ShippingAddressResponse? ShippingAddress,
    string? CancellationReason,
    IReadOnlyList<OrderLineResponse> Lines);

public sealed record OrderLineResponse(
    Guid LineId,
    Guid ProductId,
    string Sku,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

public sealed record ShippingAddressResponse(
    string Recipient,
    string Line1,
    string? Line2,
    string City,
    string PostalCode,
    string CountryCode);

public sealed record OrderSummaryResponse(Guid Id, string Status, string? Currency, decimal Total, int LineCount);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
