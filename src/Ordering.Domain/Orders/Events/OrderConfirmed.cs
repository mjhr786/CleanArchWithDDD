using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>The store accepted the order (stock was reserved).</summary>
public sealed record OrderConfirmed(OrderId OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
