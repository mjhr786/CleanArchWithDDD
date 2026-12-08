using Ordering.Domain.Orders;

namespace Ordering.Application.Abstractions;

/// <summary>
/// PORT: the configured business limits (INV-ORD-04). The RULE lives in <see cref="Order"/>; the VALUE is configuration,
/// so it enters through a port and is handed to the aggregate as an argument (ADR-0004).
/// </summary>
public interface IOrderLimitsProvider
{
    OrderLimits Current { get; }
}
