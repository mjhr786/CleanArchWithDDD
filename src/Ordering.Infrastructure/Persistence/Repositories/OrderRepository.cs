using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.Persistence.Repositories;

/// <summary>
/// The WRITE-side repository: it hands out whole <see cref="Order"/> aggregates (root and lines together, because the
/// aggregate is the unit of consistency) and takes new ones. It never returns <c>IQueryable</c>: callers describe WHAT they
/// want with a <see cref="Specification{T}"/> and do not get to compose SQL
/// (docs/05-infrastructure/repository-and-unit-of-work.md). It never saves: the unit of work does.
/// Reads for screens do NOT come through here, they use <c>ReadModel/OrderReadRepository</c>.
/// </summary>
public sealed class OrderRepository(OrderingDbContext dbContext) : IOrderRepository
{
    public Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken) =>
        dbContext.Orders.Include(order => order.Lines).FirstOrDefaultAsync(order => order.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Order>> ListAsync(Specification<Order> specification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);

        // The specification's expression tree is translated to SQL by EF; the Domain never saw EF.
        return await dbContext.Orders
            .Include(order => order.Lines)
            .Where(specification.ToExpression())
            .OrderBy(order => EF.Property<DateTimeOffset>(order, "CreatedAt"))
            .ThenBy(order => order.Id)
            .ToListAsync(cancellationToken);
    }

    public void Add(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        dbContext.Orders.Add(order);
    }
}
