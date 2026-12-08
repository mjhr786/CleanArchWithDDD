using Ordering.Api.Contracts;
using Ordering.Api.Http;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;

namespace Ordering.Api.Endpoints.Orders;

internal sealed class SetShippingAddress : IEndpoint
{
    public void Map(RouteGroupBuilder orders) =>
        orders.MapPut("/{orderId:guid}/shipping-address", Handle)
            .WithName("SetShippingAddress")
            .WithSummary("Sets (or replaces) the shipping address of a draft order. An order cannot be submitted without one.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesOrderProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> Handle(
        Guid orderId,
        SetShippingAddressRequest request,
        ICommandDispatcher commands,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var command = new SetOrderShippingAddressCommand(
            orderId, request.Recipient, request.Line1, request.Line2, request.City, request.PostalCode, request.CountryCode);

        var set = await commands.SendAsync(command, cancellationToken);
        return set.ToHttpResult(http, Results.NoContent);
    }
}
