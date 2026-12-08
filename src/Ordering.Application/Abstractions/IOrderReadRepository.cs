using Ordering.Application.Orders.Dtos;

namespace Ordering.Application.Abstractions;

/// <summary>
/// PORT for the READ side (lightweight CQRS). It returns finished DTOs straight from a projection and NEVER an
/// <see cref="Ordering.Domain.Orders.Order"/>: queries change nothing, so they have no invariants to protect and no reason
/// to pay for loading and rebuilding an aggregate. Compare with <see cref="Ordering.Domain.Orders.IOrderRepository"/>,
/// the WRITE side. Same database, two models (docs/04-application-layer/cqrs-explained.md).
/// </summary>
public interface IOrderReadRepository
{
    /// <summary>The order as the client sees it, or null when there is no such order.</summary>
    Task<OrderDto?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>One page of a customer's orders in a stable order chosen by the adapter. Page is 1-based.</summary>
    Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
}
