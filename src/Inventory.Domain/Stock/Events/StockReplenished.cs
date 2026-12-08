using Inventory.Domain.Abstractions;

namespace Inventory.Domain.Stock.Events;

/// <summary>Units were added to a stock item.</summary>
public sealed record StockReplenished(Sku Sku, Quantity Added, int NewOnHand, DateTimeOffset OccurredAt) : IDomainEvent;
