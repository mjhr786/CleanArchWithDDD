using Ordering.Domain.Abstractions;

namespace Ordering.Domain.Orders;

/// <summary>
/// Port for loading and storing <see cref="Order"/> aggregates, one repository per aggregate root.
/// Declared in the Domain in the language of the domain; implemented in Infrastructure
/// (docs/08-decision-records/adr-0006-repository-interfaces-live-in-the-domain.md).
/// There is no Update and no Save: the unit of work that commits changes is decided in the Application phase.
/// </summary>
public interface IOrderRepository
{
    /// <summary>The whole aggregate (order and lines), or null when it does not exist.</summary>
    Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken);

    /// <summary>All orders satisfying a business rule, for example <c>new OpenOrderSpecification()</c>.</summary>
    Task<IReadOnlyList<Order>> ListAsync(Specification<Order> specification, CancellationToken cancellationToken);

    void Add(Order order);
}
