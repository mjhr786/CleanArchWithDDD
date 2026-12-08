using Ordering.Api.Composition;
using Ordering.Api.Endpoints;
using Ordering.Application.Health;
using Ordering.Infrastructure;

// COMPOSITION ROOT: the one place that knows every layer and wires them together.
// It contains no business logic. If you are tempted to add an "if" about orders here, it belongs in Domain or Application.

var builder = WebApplication.CreateBuilder(args);

// Every port adapter: EF Core + SQLite persistence, outbox + poller, catalog ACL, clock, limits.
// Relative database paths are resolved against the content root, so "dotnet run" behaves the same from any folder.
builder.Services.AddInfrastructure(builder.Configuration);

// Application services are registered here, explicitly, because the Application layer
// deliberately has no dependency on a DI container.
builder.Services.AddScoped<SystemHealthChecker>();

// Dispatchers, handlers, validators and domain event handlers. Safe to call now: every port they need has an adapter.
builder.Services.AddOrderingApplication();

var app = builder.Build();

// Opt-in AND Development only: creates the schema (EnsureCreated, no migrations yet; see docs/05-infrastructure/sqlite-vs-production-database.md).
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>(PersistenceOptions.ApplyOnStartupKey))
{
    await app.Services.InitializeDatabaseAsync();
}

app.MapHealthEndpoints();

app.Run();

// Makes the entry point visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
