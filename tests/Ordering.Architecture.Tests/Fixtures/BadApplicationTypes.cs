using Ordering.Application.Messaging;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Architecture.Tests.Fixtures;

// Deliberately WRONG application types: the Application rules must flag every one of them.

/// <summary>A DTO that leaks the domain's Money (and an id list of domain ids).</summary>
public sealed record BadOrderDto(Guid Id, Money Total, IReadOnlyList<OrderId> Related);

/// <summary>A command carrying a strongly typed domain id.</summary>
public sealed record BadCommand(OrderId OrderId) : ICommand<Guid>;

/// <summary>An integration event that publishes a domain value object to other contexts.</summary>
public sealed record BadIntegrationEvent(Guid EventId, Guid CorrelationId, DateTimeOffset OccurredOn, Sku Sku)
    : Shared.Contracts.IntegrationEvent(EventId, CorrelationId, OccurredOn);

public sealed record BadQuery(Guid Id) : IQuery<string>;

/// <summary>A "query" handler that loads aggregates through the WRITE repository.</summary>
public sealed class BadQueryHandler(IOrderRepository orders) : IQueryHandler<BadQuery, string>
{
    private readonly IOrderRepository _orders = orders;

    public Task<Result<string>> HandleAsync(BadQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(_orders.ToString() ?? string.Empty));
}

// Correct shapes: the rules must stay quiet about these.

public sealed record GoodOrderDto(Guid Id, decimal Total, IReadOnlyList<string> Skus);

public sealed record GoodCommand(Guid OrderId) : ICommand<Guid>;

public sealed record GoodQuery(Guid Id) : IQuery<string>;

public sealed class GoodQueryHandler : IQueryHandler<GoodQuery, string>
{
    public Task<Result<string>> HandleAsync(GoodQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success("ok"));
}
