using Asp.Versioning;

namespace Ordering.Api.Endpoints;

public static class EndpointRegistration
{
    /// <summary>Finds every <see cref="IEndpoint"/> in this assembly, so a new feature needs no change here.</summary>
    public static IServiceCollection AddEndpoints(this IServiceCollection services)
    {
        foreach (var type in typeof(IEndpoint).Assembly.GetTypes()
                     .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IEndpoint))))
        {
            services.AddTransient(typeof(IEndpoint), type);
        }

        return services;
    }

    /// <summary>Creates the v1 "orders" group (URL segment versioning) and lets each feature map itself onto it.</summary>
    public static WebApplication MapEndpoints(this WebApplication app)
    {
        var versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();

        var orders = app.MapGroup("/api/v{version:apiVersion}/orders")
            .WithApiVersionSet(versions)
            .WithTags("Orders");

        foreach (var endpoint in app.Services.GetServices<IEndpoint>())
        {
            endpoint.Map(orders);
        }

        return app;
    }
}
