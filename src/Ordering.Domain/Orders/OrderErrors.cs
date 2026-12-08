using Ordering.Domain.Results;

namespace Ordering.Domain.Orders;

/// <summary>
/// Every expected failure of the Order aggregate in one catalogue, named after the
/// "Violation" column of docs/01-strategic-design/aggregates-and-invariants.md.
/// </summary>
public static class OrderErrors
{
    /// <summary>INV-ORD-01.</summary>
    public static readonly Error EmptyOrder = new("EmptyOrder", "An order needs at least one line before it can be submitted.");

    /// <summary>INV-ORD-03.</summary>
    public static readonly Error CurrencyMismatch = new("CurrencyMismatch", "All lines of an order must use the same currency.");

    /// <summary>INV-ORD-04.</summary>
    public static readonly Error OrderLimitExceeded = new("OrderLimitExceeded", "The order total would exceed the allowed limit.");

    /// <summary>INV-ORD-05.</summary>
    public static readonly Error OrderNotEditable = new("OrderNotEditable", "Lines and shipping address can only be changed while the order is a draft.");

    /// <summary>INV-ORD-07.</summary>
    public static readonly Error OrderAlreadyShipped = new("OrderAlreadyShipped", "A shipped order can no longer be cancelled.");

    /// <summary>INV-ORD-07.</summary>
    public static readonly Error CancellationReasonRequired = new("CancellationReasonRequired", "Cancelling an order requires a reason.");

    public static readonly Error CancellationReasonTooLong = new("CancellationReasonTooLong", "The cancellation reason is too long (maximum 200 characters).");

    /// <summary>INV-ORD-09.</summary>
    public static readonly Error DuplicateSku = new("DuplicateSku", "The order already has a line for this SKU. Change its quantity instead.");

    /// <summary>INV-ORD-10.</summary>
    public static readonly Error ShippingAddressRequired = new("ShippingAddressRequired", "A shipping address is required before the order can be submitted.");

    public static readonly Error OrderLineNotFound = new("OrderLineNotFound", "The order has no such line.");

    /// <summary>INV-ORD-06 and INV-ORD-13.</summary>
    public static Error InvalidStateTransition(OrderStatus from, OrderTrigger trigger) =>
        new("InvalidStateTransition", $"An order that is {from} cannot be {trigger} (action not allowed in this status).");

    public static Error InvalidShippingAddress(string problem) =>
        new("InvalidShippingAddress", problem);
}
