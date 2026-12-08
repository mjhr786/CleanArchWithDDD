using Microsoft.AspNetCore.Diagnostics;

namespace Ordering.Api.Http;

/// <summary>
/// Exceptions are for BUGS and outages (ADR-0005); expected failures never get here because they are Results.
/// The client gets a generic 500 with the correlation id, which is enough to find the full exception in the logs.
/// Stack traces and messages appear in the response ONLY in the Development environment.
/// </summary>
internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            // Unreadable JSON, a body that is not what the endpoint expects: the client's fault, 400, no stack trace.
            logger.LogWarning("Bad request: {Reason}", badRequest.Message);
            await ProblemFactory.Create(
                httpContext,
                StatusCodes.Status400BadRequest,
                "BadRequest",
                "Bad request",
                "The request could not be read. Check the JSON and the route values.").ExecuteAsync(httpContext);
            return true;
        }

        // The full exception goes to the log (with the correlation id from the scope), never to the client.
        logger.LogError(exception, "Unhandled exception while processing {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        var detail = environment.IsDevelopment() ? exception.ToString() : ApiErrors.Unexpected.Description;
        await ProblemFactory.Create(
            httpContext,
            StatusCodes.Status500InternalServerError,
            ApiErrors.Unexpected.Code,
            "Unexpected error",
            detail).ExecuteAsync(httpContext);
        return true;
    }
}
