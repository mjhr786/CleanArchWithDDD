namespace Ordering.Domain.Results;

/// <summary>
/// A named, expected business failure ("EmptyOrder", "CurrencyMismatch").
/// The <see cref="Code"/> is stable and machine-readable (tests, API mapping, logs);
/// the <see cref="Description"/> is for humans. See docs/03-domain-layer/result-vs-exceptions.md.
/// <para>
/// <see cref="Fields"/> is optional plain data ("which input field had which problems"). The Domain never fills it;
/// the Application's input validation does, so the Api can answer with a field-by-field "errors" object instead of one
/// sentence (docs/06-presentation/error-handling-and-problem-details.md). Two errors are the same error when their
/// codes and descriptions match; the field details are extra information about this particular occurrence.
/// </para>
/// </summary>
public sealed record Error(string Code, string Description, IReadOnlyDictionary<string, string[]>? Fields = null)
{
    public bool Equals(Error? other) => other is not null && Code == other.Code && Description == other.Description;

    public override int GetHashCode() => HashCode.Combine(Code, Description);

    public override string ToString() => $"{Code}: {Description}";
}
