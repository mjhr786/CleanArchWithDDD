using Inventory.Domain.Results;

namespace Inventory.Application.Messaging;

internal static class ResultExtensions
{
    /// <summary>A domain call that returns a plain <see cref="Result"/> becomes the command's <c>Result&lt;Unit&gt;</c>.</summary>
    public static Result<Unit> ToUnitResult(this Result result) =>
        result.IsFailure ? Result.Failure<Unit>(result.Error) : Result.Success(Unit.Value);

    /// <summary>
    /// For integration-event handlers: success, or "somebody else already handled this message", both mean the message is DONE.
    /// Any other failure is thrown so the bus redelivers it; a message is never dropped silently.
    /// </summary>
    public static void EnsureHandled<T>(this Result<T> result, string handlerName)
    {
        if (result.IsFailure && result.Error != Errors.ApplicationErrors.DuplicateMessage)
        {
            throw new InvalidOperationException($"{handlerName} could not handle the message: {result.Error}");
        }
    }
}
