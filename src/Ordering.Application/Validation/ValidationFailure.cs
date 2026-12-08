namespace Ordering.Application.Validation;

/// <summary>One thing wrong with the SHAPE of a request ("OrderId", "must not be empty").</summary>
public sealed record ValidationFailure(string PropertyName, string Message);
