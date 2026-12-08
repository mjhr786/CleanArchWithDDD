namespace Inventory.Domain.Results;

/// <summary>
/// A named, expected business failure ("InsufficientStock"). Same IDEA as Ordering's Error, deliberately a separate type:
/// the two contexts share no code, so either can change its error model without a meeting
/// (docs/07-integration/bounded-context-integration.md, "What we deliberately duplicated").
/// </summary>
public sealed record Error(string Code, string Description)
{
    public override string ToString() => $"{Code}: {Description}";
}
