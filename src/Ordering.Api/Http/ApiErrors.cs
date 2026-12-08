using Ordering.Domain.Results;

namespace Ordering.Api.Http;

/// <summary>Failures that only exist at the HTTP edge (they have no meaning in Domain or Application).</summary>
internal static class ApiErrors
{
    public static readonly Error IdempotencyKeyReuse = new(
        "IdempotencyKeyReuse", "This Idempotency-Key was already used for a different request. Use a new key for a new request.");

    public static readonly Error IdempotencyRequestInProgress = new(
        "IdempotencyRequestInProgress", "A request with this Idempotency-Key is still being processed. Retry shortly.");

    public static readonly Error InvalidIdempotencyKey = new(
        "InvalidIdempotencyKey", "The Idempotency-Key header must be 1 to 200 printable characters.");

    /// <summary>Anything that is a bug or an outage, never an expected failure.</summary>
    public static readonly Error Unexpected = new("Unexpected", "An unexpected error occurred.");

    /// <summary>A code the Api has no mapping for: a programming error, reported as 500 so it cannot be missed.</summary>
    public static Error Unmapped(Error error) =>
        new("UnmappedError", $"The error '{error.Code}' has no HTTP mapping.");
}
