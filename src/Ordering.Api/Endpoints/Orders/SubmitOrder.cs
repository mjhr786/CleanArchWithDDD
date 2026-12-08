using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Api.Idempotency;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class SubmitOrder : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPost("/{orderId:guid}/submit", Handle)
            .WithName("SubmitOrder")
            .WithSummary("Submits a draft order (Draft -> Submitted) and returns the order.")
            .WithDescription("Supports an optional Idempotency-Key header: a retry with the same key returns the original response.")
            .Produces<OrderResponse>()
            .ProducesOrderProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity)
            .AddEndpointFilter<IdempotencyFilter>();

    private static async Task<IResult> Handle(
        Guid orderId,
        ICommandDispatcher commands,
        IQueryDispatcher queries,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var submitted = await commands.SendAsync(new SubmitOrderCommand(orderId), cancellationToken);
        return await submitted.RespondWithOrderAsync(orderId, queries, http, cancellationToken);
    }
}
