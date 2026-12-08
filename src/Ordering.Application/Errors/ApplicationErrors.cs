using Ordering.Application.Validation;
using Ordering.Domain.Results;

namespace Ordering.Application.Errors;

/// <summary>
/// Failures that belong to the APPLICATION level of docs/04-application-layer/validation-strategy.md:
/// "the thing you referred to does not exist" or "the input was malformed".
/// Business-rule failures stay in <see cref="Ordering.Domain.Orders.OrderErrors"/>.
/// </summary>
public static class ApplicationErrors
{
    public static readonly Error OrderNotFound = new("OrderNotFound", "There is no order with this id.");

    public static readonly Error ProductNotFound = new("ProductNotFound", "The catalog does not know this product.");

    /// <summary>
    /// Somebody else changed the same data between our read and our write. Retrying the command (after re-reading) is the
    /// right reaction, so this is a failure the caller can act on, not an exception (docs/05-infrastructure/optimistic-concurrency.md).
    /// </summary>
    public static readonly Error ConcurrencyConflict = new("ConcurrencyConflict", "The data was changed by someone else. Reload and try again.");

    public const string ValidationFailedCode = "ValidationFailed";

    /// <summary>
    /// One <see cref="Error"/> that lists every problem ("OrderId: must not be empty; Page: must be at least 1").
    /// A production API would carry the list as structured data to build a ProblemDetails "errors" object.
    /// </summary>
    public static Error ValidationFailed(IReadOnlyList<ValidationFailure> failures) =>
        new(ValidationFailedCode, string.Join("; ", failures.Select(failure => $"{failure.PropertyName}: {failure.Message}")));
}
