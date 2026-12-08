using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class AddOrderLine : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/{orderId:guid}/lines", Handle)
            .WithName("AddOrderLine")
            .WithSummary("Adds a product to a draft order. The price comes from the catalog, never from the client.")
            .Produces<AddOrderLineResponse>(StatusCodes.Status201Created)
            .ProducesOrderProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> Handle(
        Guid orderId,
        AddOrderLineRequest request,
        ICommandDispatcher commands,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var added = await commands.SendAsync(new AddOrderLineCommand(orderId, request.ProductId, request.Quantity), cancellationToken);

        return added.ToHttpResult(http, lineId =>
            Results.Created($"/api/v1/orders/{orderId}", new AddOrderLineResponse(lineId)));
    }
}
