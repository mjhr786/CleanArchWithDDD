using Inventory.Application.Abstractions;

namespace Ordering.Api.Composition;

/// <summary>
/// ADAPTER: lets Application log through its own <see cref="IApplicationLogger"/> port while the Api uses ASP.NET Core's ILogger.
/// Lives in the Api because only the Api references the logging framework.
/// </summary>
internal sealed class InventoryApplicationLogger(ILogger logger) : IApplicationLogger
{
#pragma warning disable CA2254 // The templates are constants at every call site in Application; this adapter only forwards them.
    public void Information(string messageTemplate, params object?[] values) =>
        logger.Log(LogLevel.Information, messageTemplate, values);

    public void Warning(string messageTemplate, params object?[] values) =>
        logger.Log(LogLevel.Warning, messageTemplate, values);

    public void Error(Exception exception, string messageTemplate, params object?[] values) =>
        logger.Log(LogLevel.Error, exception, messageTemplate, values);
#pragma warning restore CA2254
}
