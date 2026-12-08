using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders.Events;

/// <summary>One line as other contexts need to know it: what and how many.</summary>
public sealed record SubmittedLine(Sku Sku, Quantity Quantity);

/// <summary>
/// The customer committed to the order. Inventory reacts by reserving stock (policy P1 in event-storming.md),
/// so the event carries everything Inventory needs and nothing more.
/// </summary>
public sealed record OrderSubmitted(
    OrderId OrderId,
    CustomerId CustomerId,
    IReadOnlyList<SubmittedLine> Lines,
    Money Total,
    DateTimeOffset OccurredAt) : IDomainEvent;
