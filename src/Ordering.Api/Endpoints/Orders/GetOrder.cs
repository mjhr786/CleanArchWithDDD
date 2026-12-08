using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Queries;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class GetOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapGet("/{orderId:guid}", Handle)
            .WithName("GetOrder")
            .WithSummary("Returns one order with its lines.")
            .Produces<OrderResponse>()
            .ProducesOrderProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound);

    private static async Task<IResult> Handle(
        Guid orderId,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var order = await queries.QueryAsync(new GetOrderByIdQuery(orderId), cancellationToken);
        return order.ToHttpResult(http, dto => Results.Ok(dto.ToResponse()));
    }
}
