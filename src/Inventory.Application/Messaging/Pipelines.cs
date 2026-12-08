using Inventory.Application.Abstractions;
using Inventory.Application.Messaging.Decorators;

namespace Inventory.Application.Messaging;

/// <summary>
/// THE place where decorator ORDER is decided for Inventory (outermost first):
/// Logging( Validation( ConcurrencyRetry( UnitOfWork( handler ) ) ) ).
/// <list type="number">
/// <item>Logging outermost: it sees everything, including a command that gave up after its retries.</item>
/// <item>Validation before the retry: a malformed command is rejected once, not retried.</item>
/// <item>Retry OUTSIDE the unit of work: each attempt is a whole new run of handler + commit on freshly loaded data.</item>
/// <item>Unit of work innermost: it commits right after the handler.</item>
/// </list>
/// Ordering's pipeline has no retry decorator: Inventory needs one because many orders compete for the same few stock items.
/// </summary>
public static class Pipelines
{
    public static IReadOnlyList<ICommandDecoratorFactory> ForCommands(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return
        [
            new LoggingCommandDecoratorFactory(services.GetRequired<IApplicationLogger>()),
            new ValidationCommandDecoratorFactory(services),
            new ConcurrencyRetryCommandDecoratorFactory(services.GetRequired<ConcurrencyRetryOptions>(), services.GetRequired<IApplicationLogger>()),
            new UnitOfWorkCommandDecoratorFactory(services.GetRequired<IUnitOfWork>()),
        ];
    }

    public static IReadOnlyList<IQueryDecoratorFactory> ForQueries(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return
        [
            new LoggingQueryDecoratorFactory(services.GetRequired<IApplicationLogger>()),
            new ValidationQueryDecoratorFactory(services),
        ];
    }
}
