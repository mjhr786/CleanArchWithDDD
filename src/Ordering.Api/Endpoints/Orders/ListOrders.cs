using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Queries;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class ListOrders : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapGet("/", Handle)
            .WithName("ListOrders")
            .WithSummary("Lists one customer's orders, newest first, one page at a time.")
            .Produces<PagedResponse<OrderSummaryResponse>>()
            .ProducesOrderProblems(StatusCodes.Status400BadRequest);

    private static async Task<IResult> Handle(
        Guid customerId,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = ListOrdersForCustomerQuery.DefaultPageSize)
    {
        var result = await queries.QueryAsync(new ListOrdersForCustomerQuery(customerId, page, pageSize), cancellationToken);
        return result.ToHttpResult(http, paged => Results.Ok(paged.ToResponse()));
    }
}
