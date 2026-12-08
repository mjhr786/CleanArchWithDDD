using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class RemoveOrderLine : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapDelete("/{orderId:guid}/lines/{lineId:guid}", Handle)
            .WithName("RemoveOrderLine")
            .WithSummary("Removes one line from a draft order.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesOrderProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

    private static async Task<IResult> Handle(
        Guid orderId,
        Guid lineId,
        ICommandDispatcher commands,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var removed = await commands.SendAsync(new RemoveOrderLineCommand(orderId, lineId), cancellationToken);
        return removed.ToHttpResult(http, Results.NoContent);
    }
}
