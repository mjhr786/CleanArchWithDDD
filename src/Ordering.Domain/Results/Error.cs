namespace Ordering.Domain.Results;

/// <summary>
/// A named, expected business failure ("EmptyOrder", "CurrencyMismatch").
/// The <see cref="Code"/> is stable and machine-readable (tests, API mapping, logs);
/// the <see cref="Description"/> is for humans. See docs/03-domain-layer/result-vs-exceptions.md.
/// </summary>
public sealed record Error(string Code, string Description)
{
    public override string ToString() => $"{Code}: {Description}";
}
