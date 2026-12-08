using System.Reflection;
using Ordering.Application.Health;
using Ordering.Domain.Abstractions;
using Ordering.Infrastructure;

namespace Ordering.Architecture.Tests.Support;

/// <summary>The four production assemblies, plus the namespaces they must live in.</summary>
internal static class ProductionAssemblies
{
    public static readonly Assembly Domain = typeof(IDomainEvent).Assembly;
    public static readonly Assembly Application = typeof(SystemHealthChecker).Assembly;
    public static readonly Assembly Infrastructure = typeof(PersistenceOptions).Assembly;
    public static readonly Assembly Api = typeof(Program).Assembly;

    public const string DomainNamespace = "Ordering.Domain";
    public const string ApplicationNamespace = "Ordering.Application";
    public const string InfrastructureNamespace = "Ordering.Infrastructure";
    public const string ApiNamespace = "Ordering.Api";

    /// <summary>
    /// Convention (ADR-0002): everything that exists only because the database is SQLite lives here.
    /// </summary>
    public const string SqliteSpecificNamespace = "Ordering.Infrastructure.Persistence.SqliteSpecific";
}
