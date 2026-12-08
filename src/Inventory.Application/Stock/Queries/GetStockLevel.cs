using Inventory.Application.Abstractions;
using Inventory.Application.Errors;
using Inventory.Application.Messaging;
using Inventory.Application.Stock.Dtos;
using Inventory.Application.Validation;
using Inventory.Domain.Results;

namespace Inventory.Application.Stock.Queries;

public sealed record GetStockLevelQuery(string Sku) : IQuery<StockLevelDto>;

public sealed class GetStockLevelQueryValidator : IValidator<GetStockLevelQuery>
{
    public IReadOnlyList<ValidationFailure> Validate(GetStockLevelQuery query)
    {
        var checks = new InputChecks();
        checks.RequireText(query.Sku, nameof(query.Sku), 32);
        return checks.Failures;
    }
}

/// <summary>Reads through the read port; never loads an aggregate (same rule as Ordering's queries).</summary>
public sealed class GetStockLevelQueryHandler(IStockReadRepository reads) : IQueryHandler<GetStockLevelQuery, StockLevelDto>
{
    public async Task<Result<StockLevelDto>> HandleAsync(GetStockLevelQuery query, CancellationToken cancellationToken)
    {
        var level = await reads.GetStockLevelAsync(query.Sku.Trim().ToUpperInvariant(), cancellationToken);
        return level is null
            ? Result.Failure<StockLevelDto>(ApplicationErrors.StockItemNotFound)
            : Result.Success(level);
    }
}
