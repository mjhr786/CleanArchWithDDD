using Ordering.Api.Contracts;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Queries;
using Ordering.Domain.Results;

namespace Ordering.Api.Http;

/// <summary>
/// The only bridge between "what the application returned" (<see cref="Result"/>) and "what HTTP says". Endpoints call these
/// two methods and nothing else decides a status code for a failure.
/// </summary>
internal static class ResultHttpExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result, HttpContext http, Func<T, IResult> onSuccess) =>
        result.IsFailure ? ProblemFactory.FromError(http, result.Error) : onSuccess(result.Value);

    public static IResult ToHttpResult(this Result result, HttpContext http, Func<IResult> onSuccess) =>
        result.IsFailure ? ProblemFactory.FromError(http, result.Error) : onSuccess();

    /// <summary>If the command failed, map the failure; otherwise read the order back (read side) and return it.</summary>
    public static async Task<IResult> RespondWithOrderAsync(
        this Result commandResult,
        Guid orderId,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        if (commandResult.IsFailure)
        {
            return ProblemFactory.FromError(http, commandResult.Error);
        }

        var order = await queries.QueryAsync(new GetOrderByIdQuery(orderId), cancellationToken);
        return order.ToHttpResult(http, dto => Results.Ok(dto.ToResponse()));
    }
}
