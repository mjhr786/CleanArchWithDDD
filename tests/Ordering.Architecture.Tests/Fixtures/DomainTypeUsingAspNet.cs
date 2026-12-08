using Microsoft.AspNetCore.Http;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. Stands in for a Domain class that references ASP.NET.</summary>
public sealed class DomainTypeUsingAspNet
{
    public HttpContext? Context { get; init; }
}
