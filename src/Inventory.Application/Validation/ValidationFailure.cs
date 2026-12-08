namespace Inventory.Application.Validation;

/// <summary>One thing wrong with the SHAPE of a request ("Sku", "must not be empty").</summary>
public sealed record ValidationFailure(string PropertyName, string Message);
