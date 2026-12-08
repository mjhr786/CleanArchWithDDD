using Inventory.Domain.Abstractions;
using Inventory.Domain.Results;
using Inventory.Domain.Stock.Events;

namespace Inventory.Domain.Stock;

/// <summary>
/// The StockItem AGGREGATE ROOT: how many units of ONE sku exist and how many of them are promised to orders.
/// <list type="bullet">
/// <item>INV-INV-01: cannot reserve more than <see cref="Available"/>.</item>
/// <item>INV-INV-02: every movement is a positive <see cref="Quantity"/> (held by the type).</item>
/// <item>INV-INV-03: cannot release more than is <see cref="Reserved"/>.</item>
/// <item>INV-INV-04: available = onHand - reserved is never negative. It holds by construction: the only way to lower
/// <see cref="Available"/> is <see cref="Reserve"/>, which refuses to go below zero; <see cref="Create"/> refuses a negative start.</item>
/// </list>
/// A StockItem raises no event for Reserve/Release: the unit of work that matters to the outside world is the whole ORDER's
/// reservation, announced by <see cref="Reservations.StockReservation"/>. Replenishing IS a fact about the item, so it raises
/// <see cref="StockReplenished"/>.
/// </summary>
public sealed class StockItem : AggregateRoot<Sku>
{
    /// <summary>For the persistence layer only.</summary>
    private StockItem()
        : base(default!)
    {
    }

    private StockItem(Sku sku, int onHand)
        : base(sku)
    {
        OnHand = onHand;
    }

    public int OnHand { get; private set; }

    public int Reserved { get; private set; }

    /// <summary>Derived, never stored (INV-INV-04 says there must not be a second copy that could disagree).</summary>
    public int Available => OnHand - Reserved;

    public static Result<StockItem> Create(Sku sku, int onHand)
    {
        ArgumentNullException.ThrowIfNull(sku);

        return onHand < 0
            ? Result.Failure<StockItem>(StockErrors.NegativeOnHand)
            : Result.Success(new StockItem(sku, onHand));
    }

    /// <summary>INV-INV-01. Changes nothing when it fails.</summary>
    public Result Reserve(Quantity quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);

        if (quantity.Value > Available)
        {
            return Result.Failure(StockErrors.InsufficientStock);
        }

        Reserved += quantity.Value;
        return Result.Success();
    }

    /// <summary>INV-INV-03. Changes nothing when it fails.</summary>
    public Result Release(Quantity quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);

        if (quantity.Value > Reserved)
        {
            return Result.Failure(StockErrors.ReleaseExceedsReserved);
        }

        Reserved -= quantity.Value;
        return Result.Success();
    }

    /// <summary>New units arrived (a delivery, a stock count correction).</summary>
    public Result Replenish(Quantity quantity, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quantity);

        OnHand += quantity.Value;
        Raise(new StockReplenished(Id, quantity, OnHand, now));
        return Result.Success();
    }
}
