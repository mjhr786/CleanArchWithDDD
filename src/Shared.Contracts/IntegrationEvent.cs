namespace Shared.Contracts;

/// <summary>
/// The envelope fields every integration event carries. A record, not an interface, so this project can stay free of
/// behaviour and the bus can read the ids without knowing any concrete event.
/// <list type="bullet">
/// <item><see cref="EventId"/>: unique per event. It is the message id consumers record in their INBOX to ignore duplicates
/// (docs/07-integration/inbox-idempotency.md).</item>
/// <item><see cref="CorrelationId"/>: identifies one business conversation (one order fulfilment) across contexts and logs.
/// The first event of a conversation creates it; every reply copies it.</item>
/// <item><see cref="OccurredOn"/>: when the producer's state change happened (UTC, from the producer's clock).</item>
/// </list>
/// </summary>
public abstract record IntegrationEvent(Guid EventId, Guid CorrelationId, DateTimeOffset OccurredOn);
