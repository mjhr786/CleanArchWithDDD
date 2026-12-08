using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>A line was added to a draft, with the price snapshot taken at that moment.</summary>
public sealed record OrderLineAdded(
    OrderId OrderId,
    OrderLineId OrderLineId,
    Sku Sku,
    Quantity Quantity,
    Money UnitPrice,
    DateTimeOffset OccurredAt) : IDomainEvent;
