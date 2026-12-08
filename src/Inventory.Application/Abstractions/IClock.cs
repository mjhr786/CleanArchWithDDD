namespace Inventory.Application.Abstractions;

/// <summary>
/// PORT: the current time. The Domain never asks for the time (ADR-0004), so the Application layer reads it
/// here once per use case and passes it in. Tests use a fixed clock and can assert exact timestamps.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
