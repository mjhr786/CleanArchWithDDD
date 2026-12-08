using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class ShipOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/{orderId:guid}/ship", Handle)
            .WithName("ShipOrder")
            .WithSummary("Ships a confirmed order (Confirmed -> Shipped) and returns the order.")
            .Produces<OrderResponse>()
            .ProducesOrderProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

    private static async Task<IResult> Handle(
        Guid orderId,
        ICommandDispatcher commands,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var done = await commands.SendAsync(new ShipOrderCommand(orderId), cancellationToken);
        return await done.RespondWithOrderAsync(orderId, queries, http, cancellationToken);
    }
}
