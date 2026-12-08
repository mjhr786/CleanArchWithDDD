using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>The shipping address of a draft was set or replaced.</summary>
public sealed record ShippingAddressSet(OrderId OrderId, DateTimeOffset OccurredAt) : IDomainEvent;
