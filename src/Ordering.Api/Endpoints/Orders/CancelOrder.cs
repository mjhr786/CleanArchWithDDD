using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class CancelOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/{orderId:guid}/cancel", Handle)
            .WithName("CancelOrder")
            .WithSummary("Cancels an order that has not shipped yet. A reason is required.")
            .Produces<OrderResponse>()
            .ProducesOrderProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> Handle(
        Guid orderId,
        CancelOrderRequest request,
        ICommandDispatcher commands,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var cancelled = await commands.SendAsync(new CancelOrderCommand(orderId, request.Reason), cancellationToken);
        return await cancelled.RespondWithOrderAsync(orderId, queries, http, cancellationToken);
    }
}
