using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;

namespace Ordering.Application.Fulfillment;

/// <summary>
/// Where one order is in the fulfilment conversation with Inventory. See the state diagram in
/// docs/07-integration/saga-and-eventual-consistency.md.
/// </summary>
public enum FulfillmentStatus
{
    /// <summary>Order submitted, the reservation request is out, no answer yet.</summary>
    AwaitingReservation = 1,

    /// <summary>Stock reserved and the order confirmed (happy path end).</summary>
    Completed = 2,

    /// <summary>Inventory said it could not reserve. The order was cancelled (compensation).</summary>
    Failed = 3,

    /// <summary>No answer within the configured time. The order was cancelled; a late reservation will be released.</summary>
    TimedOut = 4,

    /// <summary>The order was cancelled by somebody else (customer or operator); Inventory was told to release.</summary>
    Cancelled = 5,
}

/// <summary>
/// The PERSISTED state of one fulfilment process (table <c>OrderFulfillmentState</c>). It is not a business aggregate:
/// it holds no business rule, only "which step are we in". It still behaves like one for persistence (loaded by id, changed
/// through methods, saved with a version token), so it reuses <see cref="AggregateRoot{TId}"/>.
/// It lives in Application because it is COORDINATION between contexts, and coordination is an application concern.
/// <para>
/// Every transition method returns false when the current status does not allow it. That is how late and duplicate messages
/// are tolerated: a message that arrives in the wrong state is simply "not applicable", never an exception.
/// </para>
/// </summary>
public sealed class OrderFulfillmentState : AggregateRoot<OrderId>
{
    /// <summary>For the persistence layer only.</summary>
    private OrderFulfillmentState()
        : base(default)
    {
    }

    private OrderFulfillmentState(OrderId orderId, Guid correlationId, DateTimeOffset now)
        : base(orderId)
    {
        CorrelationId = correlationId;
        Status = FulfillmentStatus.AwaitingReservation;
        StartedOn = now;
        LastUpdatedOn = now;
    }

    /// <summary>Copied into every message of this conversation so logs from both contexts can be joined.</summary>
    public Guid CorrelationId { get; private set; }

    public FulfillmentStatus Status { get; private set; }

    public DateTimeOffset StartedOn { get; private set; }

    public DateTimeOffset LastUpdatedOn { get; private set; }

    public static OrderFulfillmentState Start(OrderId orderId, Guid correlationId, DateTimeOffset now) =>
        new(orderId, correlationId, now);

    public bool IsAwaitingReservation => Status == FulfillmentStatus.AwaitingReservation;

    public bool MarkCompleted(DateTimeOffset now) => Move(FulfillmentStatus.Completed, now, FulfillmentStatus.AwaitingReservation);

    public bool MarkFailed(DateTimeOffset now) => Move(FulfillmentStatus.Failed, now, FulfillmentStatus.AwaitingReservation);

    public bool MarkTimedOut(DateTimeOffset now) => Move(FulfillmentStatus.TimedOut, now, FulfillmentStatus.AwaitingReservation);

    /// <summary>Allowed while waiting AND after completion (late cancellation: confirmed, then cancelled before shipping).</summary>
    public bool MarkCancelled(DateTimeOffset now) =>
        Move(FulfillmentStatus.Cancelled, now, FulfillmentStatus.AwaitingReservation, FulfillmentStatus.Completed);

    private bool Move(FulfillmentStatus next, DateTimeOffset now, params FulfillmentStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
        {
            return false;
        }

        Status = next;
        LastUpdatedOn = now;
        return true;
    }
}
