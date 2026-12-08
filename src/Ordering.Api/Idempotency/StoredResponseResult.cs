using System.Text;
using Ordering.Application.Abstractions;

namespace Ordering.Api.Idempotency;

/// <summary>Writes a captured response (status, content type, body, Location). Used for the first answer and for every replay, so both are byte-identical.</summary>
internal sealed class StoredResponseResult(StoredResponse response, bool replayed) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = response.StatusCode;
        if (response.ContentType is not null)
        {
            httpContext.Response.ContentType = response.ContentType;
        }

        if (response.Location is not null)
        {
            httpContext.Response.Headers.Location = response.Location;
        }

        if (replayed)
        {
            httpContext.Response.Headers[IdempotencyFilter.ReplayedHeader] = "true";
        }

        if (!string.IsNullOrEmpty(response.Body))
        {
            await httpContext.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(response.Body), httpContext.RequestAborted);
        }
    }
}
