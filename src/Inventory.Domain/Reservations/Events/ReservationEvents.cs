using Inventory.Domain.Abstractions;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Reservations.Events;

/// <summary>One reserved SKU and quantity, as an event carries it.</summary>
public sealed record ReservedStock(Sku Sku, Quantity Quantity);

/// <summary>Every line of an order's reservation is held.</summary>
public sealed record StockReserved(ReservationId ReservationId, IReadOnlyList<ReservedStock> Lines, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Nothing was reserved for the order, and why.</summary>
public sealed record StockReservationFailed(ReservationId ReservationId, ReservationFailure Reason, Sku Sku, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>A held reservation was given back.</summary>
public sealed record StockReleased(ReservationId ReservationId, IReadOnlyList<ReservedStock> Lines, DateTimeOffset OccurredAt) : IDomainEvent;
