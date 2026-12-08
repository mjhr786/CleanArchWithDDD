namespace Inventory.Application.Validation;

/// <summary>
/// A tiny collector with the handful of SHAPE checks every validator needs (required, length, range).
/// Deliberately small: a check that knows what an order is would be a business rule in the wrong place.
/// </summary>
public sealed class InputChecks
{
    private readonly List<ValidationFailure> _failures = [];

    public IReadOnlyList<ValidationFailure> Failures => _failures;

    public void Fail(string name, string message) => _failures.Add(new ValidationFailure(name, message));

    public void RequireId(Guid value, string name)
    {
        if (value == Guid.Empty)
        {
            _failures.Add(new ValidationFailure(name, "must not be empty."));
        }
    }

    public void RequireText(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _failures.Add(new ValidationFailure(name, "is required."));
            return;
        }

        LimitLength(value, name, maxLength);
    }

    /// <summary>For text the DOMAIN decides is required or not: only guards against absurdly large payloads.</summary>
    public void LimitLength(string? value, string name, int maxLength)
    {
        if (value is not null && value.Length > maxLength)
        {
            _failures.Add(new ValidationFailure(name, $"must be at most {maxLength} characters."));
        }
    }

    public void RequireInRange(int value, string name, int min, int max)
    {
        if (value < min || value > max)
        {
            _failures.Add(new ValidationFailure(name, $"must be between {min} and {max}."));
        }
    }
}
