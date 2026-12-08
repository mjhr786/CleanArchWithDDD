namespace Ordering.Infrastructure.Persistence.Idempotency;

/// <summary>
/// One row of the IdempotencyKeys table (docs/06-presentation/idempotency.md). A persistence record, not a domain object.
/// The primary key IS the client's key: the unique constraint is what makes "two requests, same key" safe.
/// </summary>
public sealed class IdempotencyRecord
{
    public string Key { get; set; } = string.Empty;

    /// <summary>SHA-256 of "what was asked" (method, path, body). Same key + different hash = the client reused a key.</summary>
    public string RequestHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedOn { get; set; }

    /// <summary>Null while the first request is still running.</summary>
    public DateTimeOffset? CompletedOn { get; set; }

    public int? ResponseStatus { get; set; }

    public string? ResponseContentType { get; set; }

    public string? ResponseBody { get; set; }

    public string? ResponseLocation { get; set; }
}
