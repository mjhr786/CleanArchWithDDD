using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ordering.Api.Http;
using Ordering.Application.Abstractions;

namespace Ordering.Api.Idempotency;

/// <summary>
/// Endpoint filter: makes "send the same POST again" safe (docs/06-presentation/idempotency.md).
/// <list type="number">
/// <item>No <c>Idempotency-Key</c> header: do nothing, the endpoint runs normally (the header is opt-in).</item>
/// <item>Hash the request (method + path + bound request body). Claim the key in the store.</item>
/// <item>Claimed: run the endpoint, capture its response, store it. Not claimed: replay (same hash, finished), 409 (same hash,
/// still running) or 422 (different hash: the client reused a key).</item>
/// </list>
/// Responses with status 5xx or 409 are NOT stored: they are not final answers (the failure may be transient), so the client's
/// retry with the same key runs again. Everything else, including 4xx, is final and replayed.
/// </summary>
internal sealed class IdempotencyFilter(IIdempotencyStore store, ILogger<IdempotencyFilter> logger) : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotency-Replayed";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!http.Request.Headers.TryGetValue(HeaderName, out var values))
        {
            return await next(context);
        }

        var key = values.ToString().Trim();
        if (key.Length is 0 or > IdempotencyLimits.MaxKeyLength || key.Any(char.IsControl))
        {
            return ProblemFactory.FromError(http, ApiErrors.InvalidIdempotencyKey);
        }

        var begin = await store.BeginAsync(key, HashRequest(context), http.RequestAborted);
        switch (begin.Outcome)
        {
            case IdempotencyOutcome.Replay:
                logger.LogInformation("Replaying the stored response for an Idempotency-Key");
                return new StoredResponseResult(begin.Stored!, replayed: true);

            case IdempotencyOutcome.KeyReuse:
                return ProblemFactory.FromError(http, ApiErrors.IdempotencyKeyReuse);

            case IdempotencyOutcome.InProgress:
                http.Response.Headers.RetryAfter = "1";
                return ProblemFactory.FromError(http, ApiErrors.IdempotencyRequestInProgress);
        }

        StoredResponse captured;
        try
        {
            captured = await CaptureAsync(http, await next(context));
        }
        catch
        {
            // Crashed before producing an answer: free the key so the client's retry is not stuck behind a ghost.
            await store.ReleaseAsync(key, CancellationToken.None);
            throw;
        }

        if (captured.StatusCode >= 500 || captured.StatusCode == StatusCodes.Status409Conflict)
        {
            await store.ReleaseAsync(key, CancellationToken.None);
        }
        else
        {
            await store.CompleteAsync(key, captured, CancellationToken.None);
        }

        return new StoredResponseResult(captured, replayed: false);
    }

    /// <summary>Runs the endpoint's result into a buffer so we can both store it and send it.</summary>
    private static async Task<StoredResponse> CaptureAsync(HttpContext http, object? result)
    {
        var original = http.Response.Body;
        await using var buffer = new MemoryStream();
        http.Response.Body = buffer;
        try
        {
            if (result is IResult executable)
            {
                await executable.ExecuteAsync(http);
            }
        }
        finally
        {
            http.Response.Body = original;
        }

        var body = buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());
        return new StoredResponse(http.Response.StatusCode, http.Response.ContentType, body, http.Response.Headers.Location.ToString() is { Length: > 0 } location ? location : null);
    }

    /// <summary>
    /// "What was asked": HTTP method, path (it carries the order id) and the request contracts the framework already bound.
    /// Hashing the BOUND objects (not raw bytes) means whitespace or property order in the client's JSON does not matter.
    /// </summary>
    private static string HashRequest(EndpointFilterInvocationContext context)
    {
        var http = context.HttpContext;
        var contracts = context.Arguments.Where(argument => argument?.GetType().Namespace == "Ordering.Api.Contracts");
        var canonical = $"{http.Request.Method} {http.Request.Path}\n{JsonSerializer.Serialize(contracts, JsonSerializerOptions.Web)}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
