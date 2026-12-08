using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class ConfirmOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/{orderId:guid}/confirm", Handle)
            .WithName("ConfirmOrder")
            .WithSummary("Confirms a submitted order (Submitted -> Confirmed) and returns the order.")
            .Produces<OrderResponse>()
            .ProducesOrderProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

    private static async Task<IResult> Handle(
        Guid orderId,
        ICommandDispatcher commands,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var done = await commands.SendAsync(new ConfirmOrderCommand(orderId), cancellationToken);
        return await done.RespondWithOrderAsync(orderId, queries, http, cancellationToken);
    }
}
