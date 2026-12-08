using Ordering.Domain.Abstractions;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>DELIBERATELY WRONG. Proves the "no public setters / fields" rules can fail.</summary>
public sealed class BadEntity(Guid id) : Entity<Guid>(id)
{
    public string WithSetter { get; set; } = string.Empty;

    public string WithInit { get; init; } = string.Empty;

#pragma warning disable CA1051 // deliberately wrong
    public string PublicField = string.Empty;
#pragma warning restore CA1051
}
