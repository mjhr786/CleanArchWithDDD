using Ordering.Application.Abstractions;
using Ordering.Application.Messaging.Decorators;

namespace Ordering.Application.Messaging;

/// <summary>
/// THE place where decorator ORDER is decided. Outermost first; the request travels down the list and the result
/// travels back up. Read it like nested function calls: Logging( Validation( UnitOfWork( handler ) ) ).
/// <list type="number">
/// <item><b>Logging outermost</b>: it sees everything, including requests rejected by validation and exceptions thrown
/// while committing. Inside the unit of work it would be blind to a failed commit.</item>
/// <item><b>Validation before the unit of work</b>: a malformed request must be rejected before anything is loaded or
/// committed. After it, we would do the work first and check the input second.</item>
/// <item><b>Unit of work innermost</b>: it wraps only the handler, so the commit happens right after the use case
/// (and the domain events are dispatched inside that commit, by the unit-of-work adapter).</item>
/// </list>
/// Tests prove each reason (tests/Ordering.Application.UnitTests/Messaging/DecoratorOrderTests.cs).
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
            new UnitOfWorkCommandDecoratorFactory(services.GetRequired<IUnitOfWork>()),
        ];
    }

    /// <summary>Queries: logging and validation only. No unit of work: there is nothing to commit and no event to dispatch.</summary>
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
