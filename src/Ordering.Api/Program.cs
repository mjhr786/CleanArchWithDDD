using Ordering.Api.Endpoints;
using Ordering.Application.Health;
using Ordering.Infrastructure;

// COMPOSITION ROOT: the one place that knows every layer and wires them together.
// It contains no business logic. If you are tempted to add an "if" about orders here, it belongs in Domain or Application.

var builder = WebApplication.CreateBuilder(args);

var persistence = builder.Configuration.GetSection(PersistenceOptions.SectionName).Get<PersistenceOptions>()
    ?? new PersistenceOptions();

// Relative paths are resolved against the content root so "dotnet run" behaves the same from any folder.
var databasePath = Path.GetFullPath(persistence.DatabasePath, builder.Environment.ContentRootPath);

builder.Services.AddInfrastructure(databasePath);

// Application services are registered here, explicitly, because the Application layer
// deliberately has no dependency on a DI container.
builder.Services.AddScoped<SystemHealthChecker>();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

app.MapHealthEndpoints();

app.Run();

// Makes the entry point visible to WebApplicationFactory<Program> in the integration tests.
public partial class Program;
