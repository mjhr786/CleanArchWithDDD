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

    /// <summary>
    /// The inbox already holds this message id: another consumer handled it between our check and our commit (the unique
    /// constraint caught the race). The caller treats it as "already done", not as a failure to retry.
    /// </summary>
    public static readonly Error DuplicateMessage = new("DuplicateMessage", "This message was already handled.");

    public const string ValidationFailedCode = "ValidationFailed";

    /// <summary>
    /// One <see cref="Error"/> that lists every problem. The description is the readable sentence for logs
    /// ("OrderId: must not be empty; Page: must be at least 1"); <see cref="Error.Fields"/> carries the same problems grouped
    /// by input name, which the Api turns into the ProblemDetails "errors" object.
    /// </summary>
    public static Error ValidationFailed(IReadOnlyList<ValidationFailure> failures) =>
        new(
            ValidationFailedCode,
            string.Join("; ", failures.Select(failure => $"{failure.PropertyName}: {failure.Message}")),
            failures
                .GroupBy(failure => failure.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(failure => failure.Message).ToArray()));
}
