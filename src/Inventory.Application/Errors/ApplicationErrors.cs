using Inventory.Application.Validation;
using Inventory.Domain.Results;

namespace Inventory.Application.Errors;

/// <summary>Application-level failures: "the thing does not exist", "the input was malformed", "we lost a race".</summary>
public static class ApplicationErrors
{
    public static readonly Error StockItemNotFound = new("StockItemNotFound", "Inventory does not stock this SKU.");

    /// <summary>Somebody else changed the same stock between our read and our write. The retry decorator reacts to exactly this error.</summary>
    public static readonly Error ConcurrencyConflict = new("ConcurrencyConflict", "The stock was changed by someone else. Reload and try again.");

    /// <summary>The retry decorator gave up: the stock stayed contended for every attempt. Clear on purpose: it is not a business answer.</summary>
    public static readonly Error ConcurrencyRetriesExhausted = new(
        "ConcurrencyRetriesExhausted",
        "The stock kept changing under this command and the retry limit was reached. Nothing was changed.");

    /// <summary>The inbox already holds this message id (see Ordering's twin of this error).</summary>
    public static readonly Error DuplicateMessage = new("DuplicateMessage", "This message was already handled.");

    public static Error ValidationFailed(IReadOnlyList<ValidationFailure> failures) =>
        new("ValidationFailed", string.Join("; ", failures.Select(failure => $"{failure.PropertyName}: {failure.Message}")));
}
