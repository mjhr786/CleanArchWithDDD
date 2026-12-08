namespace Ordering.Api.Contracts;

// REQUEST contracts: what a client may send. They are NOT the Application commands (a command carries the route's order id,
// a request does not) and NOT Domain types. They can change shape for HTTP reasons without touching the layers below.

/// <summary>Start a new empty draft order for a customer.</summary>
public sealed record CreateOrderRequest(Guid CustomerId);

/// <summary>Add a product to a draft. No price, no SKU: the catalog is the source of truth for both.</summary>
public sealed record AddOrderLineRequest(Guid ProductId, int Quantity);

public sealed record ChangeLineQuantityRequest(int Quantity);

public sealed record SetShippingAddressRequest(
    string Recipient,
    string Line1,
    string? Line2,
    string City,
    string PostalCode,
    string CountryCode);

public sealed record CancelOrderRequest(string? Reason);
