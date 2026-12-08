using Inventory.Application.Errors;
using Inventory.Application.Validation;
using Inventory.Domain.Results;

namespace Inventory.Application.Messaging.Decorators;

/// <summary>
/// Level 1 validation (input shape) as a decorator: collects EVERY failure of every validator registered for the command
/// and rejects the request before the handler (and therefore the database) is touched.
/// A command with no validators passes straight through.
/// </summary>
public sealed class ValidationCommandDecorator<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner,
    IReadOnlyList<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        var failures = validators.SelectMany(validator => validator.Validate(command)).ToList();

        return failures.Count == 0
            ? inner.HandleAsync(command, cancellationToken)
            : Task.FromResult(Result.Failure<TResult>(ApplicationErrors.ValidationFailed(failures)));
    }
}

/// <summary>Looks the command's validators up per request, so they can have scoped dependencies.</summary>
public sealed class ValidationCommandDecoratorFactory(IServiceProvider services) : ICommandDecoratorFactory
{
    public ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult> =>
        new ValidationCommandDecorator<TCommand, TResult>(inner, services.GetAll<IValidator<TCommand>>());
}

public sealed class ValidationQueryDecorator<TQuery, TResult>(
    IQueryHandler<TQuery, TResult> inner,
    IReadOnlyList<IValidator<TQuery>> validators) : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    public Task<Result<TResult>> HandleAsync(TQuery query, CancellationToken cancellationToken)
    {
        var failures = validators.SelectMany(validator => validator.Validate(query)).ToList();

        return failures.Count == 0
            ? inner.HandleAsync(query, cancellationToken)
            : Task.FromResult(Result.Failure<TResult>(ApplicationErrors.ValidationFailed(failures)));
    }
}

public sealed class ValidationQueryDecoratorFactory(IServiceProvider services) : IQueryDecoratorFactory
{
    public IQueryHandler<TQuery, TResult> Decorate<TQuery, TResult>(IQueryHandler<TQuery, TResult> inner)
        where TQuery : IQuery<TResult> =>
        new ValidationQueryDecorator<TQuery, TResult>(inner, services.GetAll<IValidator<TQuery>>());
}
