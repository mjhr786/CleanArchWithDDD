using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>The quantity of an existing line changed.</summary>
public sealed record OrderLineQuantityChanged(
    OrderId OrderId,
    OrderLineId OrderLineId,
    Quantity OldQuantity,
    Quantity NewQuantity,
    DateTimeOffset OccurredAt) : IDomainEvent;
