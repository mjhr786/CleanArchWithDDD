using Ordering.Application.Abstractions;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Dtos;
using Ordering.Application.Validation;
using Ordering.Domain.Results;

namespace Ordering.Application.Orders.Queries;

/// <summary>One page of a customer's orders. Page is 1-based.</summary>
public sealed record ListOrdersForCustomerQuery(Guid CustomerId, int Page = 1, int PageSize = ListOrdersForCustomerQuery.DefaultPageSize)
    : IQuery<PagedResult<OrderSummaryDto>>
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public sealed class ListOrdersForCustomerQueryValidator : IValidator<ListOrdersForCustomerQuery>
{
    public IReadOnlyList<ValidationFailure> Validate(ListOrdersForCustomerQuery query)
    {
        var checks = new InputChecks();
        checks.RequireId(query.CustomerId, nameof(query.CustomerId));
        checks.RequireInRange(query.Page, nameof(query.Page), 1, int.MaxValue);

        // An upper bound on page size is input validation too: it protects the database from "give me everything".
        checks.RequireInRange(query.PageSize, nameof(query.PageSize), 1, ListOrdersForCustomerQuery.MaxPageSize);
        return checks.Failures;
    }
}

public sealed class ListOrdersForCustomerQueryHandler(IOrderReadRepository readRepository)
    : IQueryHandler<ListOrdersForCustomerQuery, PagedResult<OrderSummaryDto>>
{
    public async Task<Result<PagedResult<OrderSummaryDto>>> HandleAsync(ListOrdersForCustomerQuery query, CancellationToken cancellationToken)
    {
        // A customer with no orders is an empty page, not a failure.
        var page = await readRepository.ListForCustomerAsync(query.CustomerId, query.Page, query.PageSize, cancellationToken);
        return Result.Success(page);
    }
}
