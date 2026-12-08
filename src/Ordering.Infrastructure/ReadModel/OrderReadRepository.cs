using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions;
using Ordering.Application.Orders.Dtos;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Infrastructure.ReadModel;

/// <summary>
/// The READ side (docs/04-application-layer/cqrs-explained.md): no-tracking projections straight into DTOs. No
/// <see cref="Order"/> is ever materialised, so nothing is tracked, no invariant code runs and only the needed columns
/// are fetched. It lives apart from the write repositories on purpose: different folder, different namespace, different
/// reason to change.
/// <para>
/// <b>Where SQLite bites.</b> Money is stored as integer cents, so SQL could sum it, but the CLR model says
/// <c>decimal</c> and EF refuses to translate decimal arithmetic or ordering for SQLite. So:
/// we never ORDER BY or SUM a decimal in SQL. Sorting uses CreatedAt (UTC ticks) then Id; totals are computed in memory
/// from the page's own line rows (docs/05-infrastructure/sqlite-vs-production-database.md).
/// </para>
/// </summary>
public sealed class OrderReadRepository(OrderingDbContext dbContext) : IOrderReadRepository
{
    public async Task<OrderDto?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var id = new OrderId(orderId);

        var row = await dbContext.Orders
            .AsNoTracking()
            .Where(order => order.Id == id)
            .Select(order => new
            {
                order.Id,
                order.CustomerId,
                order.Status,
                order.CancellationReason,
                Recipient = order.ShippingAddress!.Recipient,
                Line1 = order.ShippingAddress!.Line1,
                Line2 = order.ShippingAddress!.Line2,
                City = order.ShippingAddress!.City,
                PostalCode = order.ShippingAddress!.PostalCode,
                CountryCode = order.ShippingAddress!.CountryCode,
                Lines = order.Lines
                    .Select(line => new
                    {
                        line.Id,
                        line.ProductId,
                        line.Sku,
                        line.ProductName,
                        line.UnitPrice.Amount,
                        line.UnitPrice.Currency,
                        line.Quantity,
                    })
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var lines = row.Lines
            .Select(line => new OrderLineDto(
                line.Id.Value,
                line.ProductId.Value,
                line.Sku.Value,
                line.ProductName,
                line.Amount,
                line.Quantity.Value,
                Math.Round(line.Amount * line.Quantity.Value, 2, MidpointRounding.AwayFromZero)))
            .ToList();

        ShippingAddressDto? address = row.Recipient is null
            ? null
            : new ShippingAddressDto(row.Recipient, row.Line1!, row.Line2, row.City!, row.PostalCode!, row.CountryCode!);

        return new OrderDto(
            row.Id.Value,
            row.CustomerId.Value,
            row.Status.ToString(),
            row.Lines.Count == 0 ? null : row.Lines[0].Currency.Code,
            lines.Sum(line => line.LineTotal),
            address,
            row.CancellationReason?.Text,
            lines);
    }

    public async Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var id = new CustomerId(customerId);
        var forCustomer = dbContext.Orders.AsNoTracking().Where(order => order.CustomerId == id);

        var totalCount = await forCustomer.CountAsync(cancellationToken);

        // STABLE sort: newest first, and the id breaks ties, so two orders created in the same tick never swap places
        // between page 1 and page 2. Without the tie-breaker, paging can show a row twice or skip one.
        var rows = await forCustomer
            .OrderByDescending(order => EF.Property<DateTimeOffset>(order, "CreatedAt"))
            .ThenBy(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(order => new
            {
                order.Id,
                order.Status,
                Lines = order.Lines
                    .Select(line => new { line.UnitPrice.Amount, line.UnitPrice.Currency, line.Quantity })
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(row => new OrderSummaryDto(
                row.Id.Value,
                row.Status.ToString(),
                row.Lines.Count == 0 ? null : row.Lines[0].Currency.Code,
                row.Lines.Sum(line => Math.Round(line.Amount * line.Quantity.Value, 2, MidpointRounding.AwayFromZero)),
                row.Lines.Count))
            .ToList();

        return new PagedResult<OrderSummaryDto>(items, page, pageSize, totalCount);
    }
}
