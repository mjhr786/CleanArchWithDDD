using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Api.Idempotency;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class CreateOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/", Handle)
            .WithName("CreateOrder")
            .WithSummary("Starts a new empty draft order for a customer.")
            .WithDescription("Supports an optional Idempotency-Key header: a retry with the same key and body returns the original response and creates no second order.")
            .Produces<CreateOrderResponse>(StatusCodes.Status201Created)
            .ProducesOrderProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity)
            .AddEndpointFilter<IdempotencyFilter>();

    private static async Task<IResult> Handle(
        CreateOrderRequest request,
        ICommandDispatcher commands,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var created = await commands.SendAsync(new CreateDraftOrderCommand(request.CustomerId), cancellationToken);

        return created.ToHttpResult(http, orderId =>
            Results.Created($"/api/v1/orders/{orderId}", new CreateOrderResponse(orderId)));
    }
}
