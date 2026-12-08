using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Dtos;
using Ordering.Application.Validation;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Queries;

public sealed record GetOrderByIdQuery(Guid OrderId) : IQuery<OrderDto>;

public sealed class GetOrderByIdQueryValidator : IValidator<GetOrderByIdQuery>
{
    public IReadOnlyList<ValidationFailure> Validate(GetOrderByIdQuery query)
    {
        var checks = new InputChecks();
        checks.RequireId(query.OrderId, nameof(query.OrderId));
        return checks.Failures;
    }
}

/// <summary>
/// Look at the constructor: the ONLY dependency is the read port. No <c>IOrderRepository</c>, no <c>Order</c>, no domain rules.
/// An architecture test enforces that (tests/Ordering.Architecture.Tests/Rules/QueryHandlerRules.cs).
/// </summary>
public sealed class GetOrderByIdQueryHandler(IOrderReadRepository readRepository)
    : IQueryHandler<GetOrderByIdQuery, OrderDto>
{
    public async Task<Result<OrderDto>> HandleAsync(GetOrderByIdQuery query, CancellationToken cancellationToken)
    {
        var order = await readRepository.GetByIdAsync(query.OrderId, cancellationToken);

        return order is null
            ? Result.Failure<OrderDto>(ApplicationErrors.OrderNotFound)
            : Result.Success(order);
    }
}
