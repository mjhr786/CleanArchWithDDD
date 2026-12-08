using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders;

/// <summary>
/// The Order AGGREGATE ROOT: the only door into an order and its lines. Every rule in
/// docs/01-strategic-design/aggregates-and-invariants.md (INV-ORD-01..13) is enforced HERE, so no caller,
/// however careless, can leave an order in an invalid state.
///
/// Shape of the class:
/// - no public setters; state changes only through behaviour methods (INV-ORD-06, INV-ORD-12);
/// - lines are exposed read-only; they can only be added/changed/removed through the root (INV-ORD-05);
/// - totals and currency are DERIVED from the lines, never stored (INV-ORD-03, INV-ORD-11);
/// - the customer is referenced by <see cref="CustomerId"/> only, never by object;
/// - expected failures come back as <see cref="Result"/>; programming errors throw (see result-vs-exceptions.md);
/// - outside values (the order limit, the clock) are arguments, never read from configuration or the system clock.
/// </summary>
public sealed class Order : AggregateRoot<OrderId>
{
    private readonly List<OrderLine> _lines = [];

    /// <summary>For the persistence layer only. Never call it from domain code.</summary>
    private Order()
        : base(default)
    {
    }

    private Order(OrderId id, CustomerId customerId)
        : base(id)
    {
        CustomerId = customerId;
        Status = OrderStatus.Draft;
    }

    /// <summary>INV-ORD-12: set once in the constructor, no setter.</summary>
    public CustomerId CustomerId { get; }

    public OrderStatus Status { get; private set; }

    public ShippingAddress? ShippingAddress { get; private set; }

    /// <summary>Set when the order is cancelled; otherwise null.</summary>
    public CancellationReason? CancellationReason { get; private set; }

    public IReadOnlyCollection<OrderLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// INV-ORD-03: fixed by the first line and released again if the draft becomes empty.
    /// Derived from the lines, so there is no second copy that could disagree.
    /// </summary>
    public Currency? Currency => _lines.Count == 0 ? null : _lines[0].UnitPrice.Currency;

    /// <summary>INV-ORD-11: the sum of the line totals. Null while the order has no lines (no currency yet).</summary>
    public Money? Total => SumOfLines();

    /// <summary>
    /// Creates a new empty draft. An empty draft is legal (INV-ORD-01 bites at Submit).
    /// Null/empty ids are programming errors, so they throw.
    /// </summary>
    public static Order StartDraft(OrderId id, CustomerId customerId, DateTimeOffset now)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("An order needs a real identity.", nameof(id));
        }

        if (customerId.IsEmpty)
        {
            throw new ArgumentException("An order needs a customer.", nameof(customerId));
        }

        var order = new Order(id, customerId);
        order.Raise(new OrderDraftStarted(id, customerId, now));
        return order;
    }

    /// <summary>Adds a line with a price snapshot. Checks INV-ORD-05, -09, -03, -04 in that order.</summary>
    public Result<OrderLineId> AddLine(
        ProductId productId,
        Sku sku,
        string productName,
        Money unitPrice,
        Quantity quantity,
        OrderLimits limits,
        DateTimeOffset now)
    {
        if (productId.IsEmpty)
        {
            throw new ArgumentException("A line needs a real product id.", nameof(productId));
        }

        ArgumentNullException.ThrowIfNull(sku);
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentNullException.ThrowIfNull(unitPrice);
        ArgumentNullException.ThrowIfNull(quantity);
        ArgumentNullException.ThrowIfNull(limits);

        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return Result.Failure<OrderLineId>(editable.Error);
        }

        if (_lines.Any(line => line.Sku == sku))
        {
            return Result.Failure<OrderLineId>(OrderErrors.DuplicateSku);
        }

        if (Currency is not null && unitPrice.Currency != Currency)
        {
            return Result.Failure<OrderLineId>(OrderErrors.CurrencyMismatch);
        }

        var line = new OrderLine(OrderLineId.New(), productId, sku, productName.Trim(), unitPrice, quantity);
        var newTotal = (Total?.Amount ?? 0m) + line.LineTotal.Amount;
        if (limits.IsExceededBy(newTotal))
        {
            return Result.Failure<OrderLineId>(OrderErrors.OrderLimitExceeded);
        }

        _lines.Add(line);
        Raise(new OrderLineAdded(Id, line.Id, sku, quantity, unitPrice, now));
        return Result.Success(line.Id);
    }

    /// <summary>
    /// Changes the quantity of an existing line (INV-ORD-02 is held by <see cref="Quantity"/> itself).
    /// The limit is only checked when the change raises the total, so a customer can always lower
    /// quantities on an order that is over a limit that was lowered later.
    /// </summary>
    public Result ChangeLineQuantity(OrderLineId lineId, Quantity newQuantity, OrderLimits limits, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(newQuantity);
        ArgumentNullException.ThrowIfNull(limits);

        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable;
        }

        var line = _lines.Find(candidate => candidate.Id == lineId);
        if (line is null)
        {
            return Result.Failure(OrderErrors.OrderLineNotFound);
        }

        if (line.Quantity == newQuantity)
        {
            return Result.Success();
        }

        var newLineTotal = line.UnitPrice.Multiply(newQuantity);
        if (newLineTotal.IsGreaterThan(line.LineTotal))
        {
            var newTotal = Total!.Amount - line.LineTotal.Amount + newLineTotal.Amount;
            if (limits.IsExceededBy(newTotal))
            {
                return Result.Failure(OrderErrors.OrderLimitExceeded);
            }
        }

        var oldQuantity = line.Quantity;
        line.ChangeQuantity(newQuantity);
        Raise(new OrderLineQuantityChanged(Id, line.Id, oldQuantity, newQuantity, now));
        return Result.Success();
    }

    public Result RemoveLine(OrderLineId lineId, DateTimeOffset now)
    {
        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable;
        }

        var line = _lines.Find(candidate => candidate.Id == lineId);
        if (line is null)
        {
            return Result.Failure(OrderErrors.OrderLineNotFound);
        }

        _lines.Remove(line);
        Raise(new OrderLineRemoved(Id, line.Id, line.Sku, now));
        return Result.Success();
    }

    public Result SetShippingAddress(ShippingAddress address, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(address);

        var editable = EnsureEditable();
        if (editable.IsFailure)
        {
            return editable;
        }

        ShippingAddress = address;
        Raise(new ShippingAddressSet(Id, now));
        return Result.Success();
    }

    /// <summary>
    /// Draft to Submitted: the customer commits. Checks the transition first, then INV-ORD-01, -10, -04.
    /// Status changes only after every check passed, so a rejected Submit leaves the order untouched.
    /// </summary>
    public Result Submit(OrderLimits limits, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(limits);

        var next = OrderStateMachine.Fire(Status, OrderTrigger.Submit);
        if (next.IsFailure)
        {
            return next;
        }

        if (_lines.Count == 0)
        {
            return Result.Failure(OrderErrors.EmptyOrder);
        }

        if (ShippingAddress is null)
        {
            return Result.Failure(OrderErrors.ShippingAddressRequired);
        }

        if (limits.IsExceededBy(Total!.Amount))
        {
            return Result.Failure(OrderErrors.OrderLimitExceeded);
        }

        Status = next.Value;
        var submittedLines = _lines.Select(line => new SubmittedLine(line.Sku, line.Quantity)).ToList();
        Raise(new OrderSubmitted(Id, CustomerId, submittedLines.AsReadOnly(), Total, now));
        return Result.Success();
    }

    /// <summary>Submitted to Confirmed. Called by policy P2 when stock was reserved; the aggregate knows nothing about stock.</summary>
    public Result Confirm(DateTimeOffset now)
    {
        var next = OrderStateMachine.Fire(Status, OrderTrigger.Confirm);
        if (next.IsFailure)
        {
            return next;
        }

        Status = next.Value;
        Raise(new OrderConfirmed(Id, now));
        return Result.Success();
    }

    public Result Ship(DateTimeOffset now)
    {
        var next = OrderStateMachine.Fire(Status, OrderTrigger.Ship);
        if (next.IsFailure)
        {
            return next;
        }

        Status = next.Value;
        Raise(new OrderShipped(Id, now));
        return Result.Success();
    }

    /// <summary>Cancels an order that has not shipped yet (INV-ORD-07). A reason is mandatory.</summary>
    public Result Cancel(string? reason, DateTimeOffset now)
    {
        var next = OrderStateMachine.Fire(Status, OrderTrigger.Cancel);
        if (next.IsFailure)
        {
            return next;
        }

        var parsedReason = Orders.CancellationReason.Create(reason);
        if (parsedReason.IsFailure)
        {
            return parsedReason;
        }

        Status = next.Value;
        CancellationReason = parsedReason.Value;
        Raise(new OrderCancelled(Id, parsedReason.Value.Text, now));
        return Result.Success();
    }

    /// <summary>INV-ORD-05: lines and shipping address only change while the order is a draft.</summary>
    private Result EnsureEditable() =>
        Status == OrderStatus.Draft ? Result.Success() : Result.Failure(OrderErrors.OrderNotEditable);

    private Money? SumOfLines()
    {
        if (_lines.Count == 0)
        {
            return null;
        }

        var total = Money.Zero(_lines[0].UnitPrice.Currency);
        foreach (var line in _lines)
        {
            total = total.Add(line.LineTotal);
        }

        return total;
    }
}
