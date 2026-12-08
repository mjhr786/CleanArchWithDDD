using Microsoft.EntityFrameworkCore;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. Stands in for a Domain class that references EF Core.</summary>
public sealed class DomainTypeUsingEfCore
{
    public DbContext? Context { get; init; }
}
