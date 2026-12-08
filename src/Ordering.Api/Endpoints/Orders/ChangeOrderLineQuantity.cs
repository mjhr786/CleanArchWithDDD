using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class ChangeOrderLineQuantity : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPut("/{orderId:guid}/lines/{lineId:guid}/quantity", Handle)
            .WithName("ChangeOrderLineQuantity")
            .WithSummary("Sets the quantity of one line of a draft order.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesOrderProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> Handle(
        Guid orderId,
        Guid lineId,
        ChangeLineQuantityRequest request,
        ICommandDispatcher commands,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var changed = await commands.SendAsync(new ChangeOrderLineQuantityCommand(orderId, lineId, request.Quantity), cancellationToken);
        return changed.ToHttpResult(http, Results.NoContent);
    }
}
