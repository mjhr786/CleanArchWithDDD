namespace Ordering.Api.Endpoints.Orders;

/// <summary>Shared by the endpoints that answer "here is the order after your action".</summary>
internal static class OrderEndpointSupport
{
    /// <summary>Common failure documentation for endpoints that address one existing order.</summary>
    public static RouteHandlerBuilder ProducesOrderProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        foreach (var status in statuses.Append(StatusCodes.Status500InternalServerError))
        {
            if (status == StatusCodes.Status400BadRequest)
            {
                builder.ProducesValidationProblem();
            }
            else
            {
                builder.ProducesProblem(status);
            }
        }

        return builder;
    }
}
