using Ordering.Domain.Results;

namespace Ordering.Application.Messaging;

internal static class ResultExtensions
{
    /// <summary>A domain call that returns a plain <see cref="Result"/> becomes the command's <c>Result&lt;Unit&gt;</c>, keeping the same error.</summary>
    public static Result<Unit> ToUnitResult(this Result result) =>
        result.IsFailure ? Result.Failure<Unit>(result.Error) : Result.Success(Unit.Value);
}
