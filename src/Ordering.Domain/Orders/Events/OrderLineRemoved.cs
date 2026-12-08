using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>A line was removed from a draft.</summary>
public sealed record OrderLineRemoved(OrderId OrderId, OrderLineId OrderLineId, Sku Sku, DateTimeOffset OccurredAt) : IDomainEvent;
