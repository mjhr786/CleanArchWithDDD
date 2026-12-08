using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.UnitTests.Support;
using Ordering.Application.Validation;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Results;

namespace Ordering.Application.UnitTests.Messaging;

/// <summary>A command that exists only for these tests, so the pipeline is tested without any business rules in the way.</summary>
public sealed record PingCommand(string? Name) : ICommand<string>;

public sealed class PingValidator : IValidator<PingCommand>
{
    public IReadOnlyList<ValidationFailure> Validate(PingCommand command) =>
        string.IsNullOrWhiteSpace(command.Name) ? [new ValidationFailure(nameof(PingCommand.Name), "is required.")] : [];
}

public sealed class PingHandler(Journal journal) : ICommandHandler<PingCommand, string>
{
    public Task<Result<string>> HandleAsync(PingCommand command, CancellationToken cancellationToken)
    {
        journal.Add("handler");
        return Task.FromResult(command.Name == "reject"
            ? Result.Failure<string>(new Error("Rejected", "The handler said no."))
            : Result.Success($"pong {command.Name}"));
    }
}

public sealed record PingQuery(string? Name) : IQuery<string>;

public sealed class PingQueryHandler : IQueryHandler<PingQuery, string>
{
    public Task<Result<string>> HandleAsync(PingQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success($"pong {query.Name}"));
}

public sealed class PingQueryValidator : IValidator<PingQuery>
{
    public IReadOnlyList<ValidationFailure> Validate(PingQuery query) =>
        string.IsNullOrWhiteSpace(query.Name) ? [new ValidationFailure(nameof(PingQuery.Name), "is required.")] : [];
}

/// <summary>A decorator that only writes "name:before" / "name:after" into the journal. Shows the nesting of a pipeline.</summary>
public sealed class TraceDecoratorFactory(string name, Journal journal) : ICommandDecoratorFactory
{
    public ICommandHandler<TCommand, TResult> Decorate<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner)
        where TCommand : ICommand<TResult> =>
        new TraceDecorator<TCommand, TResult>(inner, name, journal);

    private sealed class TraceDecorator<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner, string name, Journal journal)
        : ICommandHandler<TCommand, TResult>
        where TCommand : ICommand<TResult>
    {
        public async Task<Result<TResult>> HandleAsync(TCommand command, CancellationToken cancellationToken)
        {
            journal.Add($"{name}:before");
            var result = await inner.HandleAsync(command, cancellationToken);
            journal.Add($"{name}:after");
            return result;
        }
    }
}

public sealed class RecordingEventDispatcher(Journal journal) : IDomainEventDispatcher
{
    public List<IDomainEvent> Dispatched { get; } = [];

    public Task DispatchAsync(IReadOnlyList<IDomainEvent> domainEvents, CancellationToken cancellationToken)
    {
        Dispatched.AddRange(domainEvents);
        journal.Add($"dispatch {domainEvents.Count} event(s)");
        return Task.CompletedTask;
    }
}

internal static class ErrorCodes
{
    public const string Validation = ApplicationErrors.ValidationFailedCode;
}
