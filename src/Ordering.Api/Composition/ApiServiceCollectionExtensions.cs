using Asp.Versioning;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Ordering.Api.Endpoints;
using Ordering.Api.Http;
using Ordering.Api.Observability;
using Ordering.Infrastructure;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Seeding;
using Ordering.Infrastructure.Seeding;

namespace Ordering.Api.Composition;

/// <summary>The presentation layer's own wiring: AddApi() for services, UseApi() for the middleware order.</summary>
public static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        // One problem-details pipeline: the framework's own errors (404 unknown route, 405, ...) get the same extensions as ours.
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            ProblemFactory.DecorateFrameworkProblem(context.HttpContext, context.ProblemDetails));
        services.AddExceptionHandler<GlobalExceptionHandler>();

        // Version in the URL ("/api/v1/..."). The version number is part of the contract, so it is part of the address.
        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.ReportApiVersions = true;
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
        });

        services.AddOpenApi("v1", options => options.AddDocumentTransformer<VersionedPathsTransformer>());

        services.AddHealthChecks().AddOrderingHealthChecks();
        services.AddEndpoints();
        return services;
    }

    /// <summary>The order of this list IS the request pipeline, outermost first (docs/06-presentation/request-lifecycle.md).</summary>
    public static WebApplication UseApi(this WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<RequestLoggingMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.MapOpenApi();

        // Liveness: "is the process up?" No dependencies are checked, so a database outage never gets the process killed.
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = (http, report) => HealthResponseWriter.WriteAsync(http, report),
        });

        // Readiness: "should traffic be sent here?" Database reachable and the outbox keeping up.
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(Ordering.Infrastructure.DependencyInjection.ReadyTag),
            ResponseWriter = (http, report) => HealthResponseWriter.WriteAsync(http, report),
        });

        return app;
    }

    /// <summary>
    /// Development only: creates the schema (EnsureCreated; see docs/05-infrastructure/sqlite-vs-production-database.md) and
    /// inserts the demo customer. Both are opt-in through configuration, so nothing happens by accident.
    /// </summary>
    public static async Task PrepareDevelopmentDatabaseAsync(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        if (app.Configuration.GetValue<bool>(PersistenceOptions.ApplyOnStartupKey))
        {
            await app.Services.InitializeDatabaseAsync();
        }

        if (app.Configuration.GetValue<bool>(PersistenceOptions.SeedDemoDataKey))
        {
            await DemoDataSeeder.SeedAsync(app.Services);
        }

        // Inventory has its OWN database and its own switches: two files, two schemas, two seeds.
        if (app.Configuration.GetValue<bool>(InventoryPersistenceOptions.ApplyOnStartupKey))
        {
            await app.Services.InitializeInventoryDatabaseAsync();
        }

        if (app.Configuration.GetValue<bool>(InventoryPersistenceOptions.SeedDemoDataKey))
        {
            await InventoryDemoDataSeeder.SeedAsync(app.Services);
        }
    }
}
