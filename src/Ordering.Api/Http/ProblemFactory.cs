using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Ordering.Api.Observability;
using Ordering.Domain.Results;

namespace Ordering.Api.Http;

/// <summary>
/// The ONE place that builds an RFC 9457 problem document. Endpoints, the idempotency filter, the exception handler and the
/// framework's own status pages all end up here, so every error body has the same shape:
/// type, title, status, detail, instance + extensions code, traceId, correlationId (and errors for 400).
/// </summary>
internal static class ProblemFactory
{
    public const string TypePrefix = "urn:ordering:error:";

    /// <summary>Maps a domain/application <see cref="Error"/> through the table in <see cref="ErrorHttpMapping"/>.</summary>
    public static IResult FromError(HttpContext http, Error error)
    {
        if (!ErrorHttpMapping.TryGet(error.Code, out var rule))
        {
            http.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Ordering.Api.Errors")
                .LogError("No HTTP mapping for error code {ErrorCode}", error.Code);
            return Create(http, StatusCodes.Status500InternalServerError, ApiErrors.Unmapped(error).Code, "Unexpected error", ApiErrors.Unexpected.Description);
        }

        return Create(http, rule.Status, error.Code, rule.Title, error.Description, error.Fields);
    }

    public static IResult Create(
        HttpContext http,
        int status,
        string code,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? fields = null)
    {
        ProblemDetails problem;
        if (fields is { Count: > 0 })
        {
            problem = new HttpValidationProblemDetails(fields.ToDictionary(pair => ToCamelCase(pair.Key), pair => pair.Value));
        }
        else
        {
            problem = new ProblemDetails();
        }

        problem.Type = TypePrefix + code;
        problem.Title = title;
        problem.Status = status;
        problem.Detail = detail;
        problem.Instance = http.Request.Path;
        Decorate(http, problem, code);

        return Results.Problem(problem);
    }

    /// <summary>Adds the extensions every problem carries. Also used for problems the framework creates (404 for an unknown route, ...).</summary>
    public static void Decorate(HttpContext http, ProblemDetails problem, string? code = null)
    {
        // Only a default: problems built by FromError/Create already carry their domain code and must keep it.
        problem.Extensions.TryAdd("code", code ?? $"Http{problem.Status}");
        problem.Extensions["traceId"] = Activity.Current?.Id ?? http.TraceIdentifier;
        problem.Extensions["correlationId"] = CorrelationId.Get(http);
    }

    /// <summary>
    /// For problems the FRAMEWORK writes (unknown route, unreadable JSON, wrong method): give them our extensions and a stable
    /// type, so a client never has to handle two error shapes. Problems we built ourselves already have a code and are left alone.
    /// </summary>
    public static void DecorateFrameworkProblem(HttpContext http, ProblemDetails problem)
    {
        if (problem.Extensions.ContainsKey("code"))
        {
            Decorate(http, problem);
            return;
        }

        var code = problem.Status switch
        {
            StatusCodes.Status400BadRequest => "BadRequest",
            StatusCodes.Status404NotFound => "NotFound",
            StatusCodes.Status405MethodNotAllowed => "MethodNotAllowed",
            StatusCodes.Status415UnsupportedMediaType => "UnsupportedMediaType",
            _ => $"Http{problem.Status}",
        };
        problem.Type = TypePrefix + code;
        problem.Detail ??= problem.Status == StatusCodes.Status400BadRequest
            ? "The request could not be read. Check the JSON and the route values."
            : problem.Title ?? "The request could not be processed.";
        problem.Instance ??= http.Request.Path;
        Decorate(http, problem, code);
    }

    private static string ToCamelCase(string name) =>
        name.Length == 0 || char.IsLower(name[0]) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
