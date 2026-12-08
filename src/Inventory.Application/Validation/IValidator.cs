namespace Inventory.Application.Validation;

/// <summary>
/// Level 1 validation (docs/04-application-layer/validation-strategy.md): is the request well-formed?
/// Synchronous and pure: no database, no clock, no domain rules. If checking needs I/O it belongs in the handler (level 2);
/// if it is a business rule it belongs in the aggregate (level 3).
/// </summary>
public interface IValidator<in T>
{
    IReadOnlyList<ValidationFailure> Validate(T instance);
}
