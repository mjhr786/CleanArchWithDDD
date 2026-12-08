using Inventory.Application.Abstractions;
using Inventory.Application.Errors;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging.Decorators;

/// <summary>
/// An EXPLICIT retry policy for one specific, expected problem: "somebody else changed the same stock between my read and my
/// write" (<see cref="ApplicationErrors.ConcurrencyConflict"/>). It sits OUTSIDE the unit of work, so every attempt reloads the
/// aggregates and decides again from fresh data. That is why a retry is correct, not just hopeful: the loser of a race for the
/// last unit retries, now sees zero available, and gets a clean "insufficient stock" answer.
/// <para>
/// It is a decorator in <see cref="Pipelines"/>, visible in the list, not a hidden policy inside the repository. It retries
/// nothing else: a business failure or an exception is returned/propagated at once. After the limit it fails with the clear
/// <see cref="ApplicationErrors.ConcurrencyRetriesExhausted"/>.
/// </para>
/// </summary>
public sealed class ConcurrencyRetryCommandDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    ConcurrencyRetryOptions options,
    IApplicationLogger logger) : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= options.MaxAttempts; attempt++)
        {
            var result = await inner.HandleAsync(command, cancellationToken);
            if (result.IsSuccess || result.Error != ApplicationErrors.ConcurrencyConflict)
            {
                return result;
            }

            logger.Warning("Command {Command} hit a concurrency conflict (attempt {Attempt} of {MaxAttempts})", typeof(TCommand).Name, attempt, options.MaxAttempts);
        }

        return Result.Failure<TResult>(ApplicationErrors.ConcurrencyRetriesExhausted);
    }
}

public sealed class ConcurrencyRetryCommandDecoratorFactory(ConcurrencyRetryOptions options, IApplicationLogger logger) : ICommandDecoratorFactory
{
    public ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult> =>
        new ConcurrencyRetryCommandDecorator<TCommand, TResult>(inner, options, logger);
}

/// <summary>Settings of the retry decorator (configuration "Inventory:ConcurrencyRetry:MaxAttempts"). The FIRST try counts as attempt 1.</summary>
public sealed class ConcurrencyRetryOptions
{
    public int MaxAttempts { get; init; } = 3;
}
