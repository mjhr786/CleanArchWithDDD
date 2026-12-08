namespace Ordering.Infrastructure.Persistence.Idempotency;

/// <summary>Settings of the idempotency store (configuration section "Idempotency").</summary>
public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    /// <summary>
    /// A claim that never completed (the process died between "claimed" and "answered") blocks its key. After this long the
    /// claim counts as abandoned and the next request may take it over.
    /// </summary>
    public TimeSpan InProgressTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
