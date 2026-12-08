using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Ordering.Api.Composition;

/// <summary>
/// The routes are registered as "/api/v{version:apiVersion}/orders" so the versioning library can read the version from the
/// URL. For the OpenAPI document we show what a client actually types: "/api/v1/orders", without a "version" parameter.
/// </summary>
internal sealed class VersionedPathsTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var rewritten = new OpenApiPaths();
        foreach (var (path, item) in document.Paths)
        {
            rewritten[path.Replace("v{version}", "v1", StringComparison.Ordinal)] = item;

            foreach (var operation in (item.Operations ?? []).Values)
            {
                var versionParameters = operation.Parameters?.Where(parameter => parameter.Name == "version").ToList() ?? [];
                foreach (var parameter in versionParameters)
                {
                    operation.Parameters!.Remove(parameter);
                }
            }
        }

        document.Paths = rewritten;
        document.Info.Title = "Ordering API";
        document.Info.Version = "v1";
        return Task.CompletedTask;
    }
}
