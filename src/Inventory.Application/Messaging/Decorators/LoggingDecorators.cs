using System.Diagnostics;
using Inventory.Application.Abstractions;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging.Decorators;

/// <summary>
/// Logs every command: started, then succeeded / rejected (with the error CODE) / crashed (with the exception).
/// Never logs the command's contents: they can hold personal data (names, addresses).
/// Placed OUTERMOST so it also sees requests rejected by validation and exceptions thrown while committing.
/// </summary>
public sealed class LoggingCommandDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    IApplicationLogger logger) : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        var name = typeof(TCommand).Name;
        logger.Information("Handling command {Command}", name);
        var started = Stopwatch.GetTimestamp();

        try
        {
            var result = await inner.HandleAsync(command, cancellationToken);
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            if (result.IsSuccess)
            {
                logger.Information("Command {Command} succeeded in {ElapsedMs} ms", name, elapsedMs);
            }
            else
            {
                logger.Warning("Command {Command} was rejected with {ErrorCode} in {ElapsedMs} ms", name, result.Error.Code, elapsedMs);
            }

            return result;
        }
        catch (Exception exception)
        {
            logger.Error(exception, "Command {Command} crashed", name);
            throw;
        }
    }
}

public sealed class LoggingCommandDecoratorFactory(IApplicationLogger logger) : ICommandDecoratorFactory
{
    public ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult> =>
        new LoggingCommandDecorator<TCommand, TResult>(inner, logger);
}

/// <summary>The same behaviour for queries.</summary>
public sealed class LoggingQueryDecorator<TQuery, TResult>(
    IQueryHandler<TQuery, TResult> inner,
    IApplicationLogger logger) : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    public async Task<Result<TResult>> HandleAsync(TQuery query, CancellationToken cancellationToken)
    {
        var name = typeof(TQuery).Name;
        var started = Stopwatch.GetTimestamp();

        try
        {
            var result = await inner.HandleAsync(query, cancellationToken);
            var elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;

            if (result.IsSuccess)
            {
                logger.Information("Query {Query} succeeded in {ElapsedMs} ms", name, elapsedMs);
            }
            else
            {
                logger.Warning("Query {Query} was rejected with {ErrorCode} in {ElapsedMs} ms", name, result.Error.Code, elapsedMs);
            }

            return result;
        }
        catch (Exception exception)
        {
            logger.Error(exception, "Query {Query} crashed", name);
            throw;
        }
    }
}

public sealed class LoggingQueryDecoratorFactory(IApplicationLogger logger) : IQueryDecoratorFactory
{
    public IQueryHandler<TQuery, TResult> Decorate<TQuery, TResult>(IQueryHandler<TQuery, TResult> inner)
        where TQuery : IQuery<TResult> =>
        new LoggingQueryDecorator<TQuery, TResult>(inner, logger);
}
