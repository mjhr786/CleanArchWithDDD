using Ordering.Api.Composition;
using Ordering.Api.Endpoints;
using Ordering.Infrastructure;

// COMPOSITION ROOT: the one place that knows every layer. It wires things together and contains no business logic.
// If you are tempted to add an "if" about orders here, it belongs in Domain or Application.

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();                        // dispatchers, handlers, validators (Application has no container reference)
builder.Services.AddInfrastructure(builder.Configuration); // every port adapter: EF Core + SQLite, outbox, catalog ACL, clock, limits
builder.Services.AddApi();                                // HTTP concerns: problem details, versioning, OpenAPI, health, endpoints

var app = builder.Build();

await app.PrepareDevelopmentDatabaseAsync();              // Development only and opt-in: create schema + demo data
app.UseApi();                                             // middleware order, health, OpenAPI
app.MapEndpoints();                                       // every IEndpoint, under /api/v1/orders

app.Run();

// Makes the entry point visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
