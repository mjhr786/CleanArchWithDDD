namespace Ordering.Api.Http;

/// <summary>One row of the Error -> HTTP table: which status, and which short title.</summary>
internal sealed record ErrorRule(int Status, string Title);

/// <summary>
/// THE table. Every expected failure the application can produce (<c>Error.Code</c>) is listed here exactly once, and the
/// table is documented in docs/06-presentation/error-handling-and-problem-details.md. A test
/// (<c>ErrorMappingTests</c>) fails when somebody adds an error to the Domain/Application and forgets this table.
/// <list type="bullet">
/// <item>400: the REQUEST is malformed (shape). The client must fix the request.</item>
/// <item>404: the thing addressed by the URL does not exist.</item>
/// <item>409: the request is fine but conflicts with the CURRENT STATE (wrong status, duplicate, somebody else changed it).</item>
/// <item>422: the request is well-formed but breaks a BUSINESS RULE regardless of timing.</item>
/// </list>
/// </summary>
internal static class ErrorHttpMapping
{
    private const string Validation = "Validation failed";
    private const string NotFound = "Resource not found";
    private const string Conflict = "Conflict with the current state";
    private const string Rule = "Business rule violated";

    private static readonly Dictionary<string, ErrorRule> Rules = new(StringComparer.Ordinal)
    {
        // Application: shape and existence.
        ["ValidationFailed"] = new(StatusCodes.Status400BadRequest, Validation),
        ["OrderNotFound"] = new(StatusCodes.Status404NotFound, NotFound),
        ["OrderLineNotFound"] = new(StatusCodes.Status404NotFound, NotFound),
        ["ProductNotFound"] = new(StatusCodes.Status422UnprocessableEntity, "Unknown product"),
        ["ConcurrencyConflict"] = new(StatusCodes.Status409Conflict, "Concurrent modification"),

        // Cannot come from an HTTP request today (only the message consumers meet the inbox), but every ApplicationErrors code
        // must be mapped (a test enforces it), so an HTTP path added later cannot leak a 500 UnmappedError.
        ["DuplicateMessage"] = new(StatusCodes.Status409Conflict, "Message already handled"),

        // Domain: conflicts with the current state of the aggregate (it would be fine in another state).
        ["InvalidStateTransition"] = new(StatusCodes.Status409Conflict, Conflict),
        ["OrderNotEditable"] = new(StatusCodes.Status409Conflict, Conflict),
        ["OrderAlreadyShipped"] = new(StatusCodes.Status409Conflict, Conflict),
        ["DuplicateSku"] = new(StatusCodes.Status409Conflict, Conflict),

        // Domain: the data itself breaks a rule.
        ["EmptyOrder"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["CurrencyMismatch"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["OrderLimitExceeded"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["ShippingAddressRequired"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["CancellationReasonRequired"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["CancellationReasonTooLong"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["InvalidShippingAddress"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["InvalidQuantity"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["NegativeAmount"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["InvalidCurrency"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["InvalidSku"] = new(StatusCodes.Status422UnprocessableEntity, Rule),
        ["DisplayNameRequired"] = new(StatusCodes.Status422UnprocessableEntity, Rule),

        // Api-level (idempotency) codes, produced by the Api itself, not by Domain/Application.
        [ApiErrors.IdempotencyKeyReuse.Code] = new(StatusCodes.Status422UnprocessableEntity, "Idempotency key reused"),
        [ApiErrors.IdempotencyRequestInProgress.Code] = new(StatusCodes.Status409Conflict, "Request in progress"),
        [ApiErrors.InvalidIdempotencyKey.Code] = new(StatusCodes.Status400BadRequest, Validation),
    };

    /// <summary>Every code that has a row. Used by the documentation test.</summary>
    public static IReadOnlyCollection<string> MappedCodes => Rules.Keys;

    public static bool TryGet(string code, out ErrorRule rule) => Rules.TryGetValue(code, out rule!);
}
