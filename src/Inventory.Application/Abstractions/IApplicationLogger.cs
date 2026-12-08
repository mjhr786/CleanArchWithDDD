namespace Inventory.Application.Abstractions;

/// <summary>
/// PORT: logging, in the words Application needs. Application may not reference a logging package (CLAUDE.md allows no
/// unlisted dependency), and a port keeps tests trivial: a fake that remembers messages. The Api adapts it to ILogger.
/// Message templates use {Name} placeholders so a structured logger can index the values.
/// </summary>
public interface IApplicationLogger
{
    void Information(string messageTemplate, params object?[] values);

    void Warning(string messageTemplate, params object?[] values);

    void Error(Exception exception, string messageTemplate, params object?[] values);
}
