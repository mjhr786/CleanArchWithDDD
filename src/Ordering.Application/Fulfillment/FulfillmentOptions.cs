namespace Ordering.Application.Fulfillment;

/// <summary>Settings of the fulfilment process (configuration section "Fulfillment"). Read by Infrastructure, used by Application.</summary>
public sealed class FulfillmentOptions
{
    /// <summary>How long to wait for Inventory's answer before the order is cancelled ("Fulfillment:ReservationTimeout").</summary>
    public TimeSpan ReservationTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>How many overdue processes one timeout run handles ("Fulfillment:TimeoutBatchSize").</summary>
    public int TimeoutBatchSize { get; init; } = 50;
}
