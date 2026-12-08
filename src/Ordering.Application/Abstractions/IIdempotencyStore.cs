namespace Ordering.Application.Abstractions;

/// <summary>
/// Port: remembers "this Idempotency-Key was already used, and this is what we answered", so a client that retries a request
/// (timeout, dropped connection, double click) gets the SAME answer instead of the action running twice
/// (docs/06-presentation/idempotency.md).
/// <para>
/// It lives in Application only because the adapter lives in Infrastructure and dependencies point inwards; the caller is the
/// Api's idempotency endpoint filter. It speaks in primitives (strings, status code, body text) because it stores an HTTP-level
/// answer, not a business object. Business operations stay idempotent through their own rules (submitting twice fails the state
/// machine); this port exists for the cases where the client needs the original answer back.
/// </para>
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Claims the key for this request, or reports why it cannot. Safe against two concurrent callers with the same key:
    /// exactly one gets <see cref="IdempotencyOutcome.Started"/> (the database's unique constraint decides, not an if-then-insert).
    /// </summary>
    Task<IdempotencyBegin> BeginAsync(string key, string requestHash, CancellationToken cancellationToken);

    /// <summary>Stores the answer, so later requests with the same key replay it.</summary>
    Task CompleteAsync(string key, StoredResponse response, CancellationToken cancellationToken);

    /// <summary>Forgets a claim that did not produce a replayable answer (the request crashed), so the client can retry.</summary>
    Task ReleaseAsync(string key, CancellationToken cancellationToken);
}

public enum IdempotencyOutcome
{
    /// <summary>First time: run the request, then call CompleteAsync (or ReleaseAsync if it crashed).</summary>
    Started,

    /// <summary>Same key, same request, already answered: replay <see cref="IdempotencyBegin.Stored"/>.</summary>
    Replay,

    /// <summary>Same key, same request, but the first one has not finished yet.</summary>
    InProgress,

    /// <summary>Same key, DIFFERENT request. Reusing a key for something else is a client bug.</summary>
    KeyReuse,
}

public sealed record IdempotencyBegin(IdempotencyOutcome Outcome, StoredResponse? Stored = null);

/// <summary>The part of an HTTP response worth replaying.</summary>
public sealed record StoredResponse(int StatusCode, string? ContentType, string? Body, string? Location = null);

/// <summary>Limits of the Idempotency-Key header, shared by the Api (validates) and the store (column size).</summary>
public static class IdempotencyLimits
{
    public const int MaxKeyLength = 200;
}
