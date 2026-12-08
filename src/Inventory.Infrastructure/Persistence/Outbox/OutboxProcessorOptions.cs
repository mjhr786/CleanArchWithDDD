namespace Inventory.Infrastructure.Persistence.Outbox;

/// <summary>Settings of the outbox poller (configuration section "Outbox").</summary>
public sealed class OutboxProcessorOptions
{
    public const string SectionName = "Outbox";

    /// <summary>How long to sleep when a poll found nothing. Polling is the price of not depending on provider features (no LISTEN/NOTIFY, no SKIP LOCKED).</summary>
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>The most messages one poll will deliver.</summary>
    public int BatchSize { get; init; } = 20;

    /// <summary>After this many failed deliveries a message is a POISON message: it stays in the table with its error and is skipped.</summary>
    public int MaxRetries { get; init; } = 5;

    /// <summary>
    /// False = the poller is not registered as a hosted service ("Outbox:RunProcessor"). Tests turn it off and call
    /// <c>OutboxProcessor.ProcessOnceAsync</c> themselves, so no timer makes them flaky.
    /// </summary>
    public bool RunProcessor { get; init; } = true;
}
