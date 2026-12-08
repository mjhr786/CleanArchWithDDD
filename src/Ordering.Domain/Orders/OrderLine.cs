using Ordering.Domain.Abstractions;
using Ordering.Domain.Shared;

namespace Ordering.Domain.Orders;

/// <summary>
/// One line of an order: an ENTITY (it has an identity, and its quantity changes over time) that lives
/// INSIDE the Order aggregate. Outside code can read it but cannot create or change it:
/// the constructor and <see cref="ChangeQuantity"/> are <c>internal</c>, so only the aggregate root can use them.
/// The unit price is a snapshot taken when the line was added and never changes (INV-ORD-08):
/// there is simply no way to set it.
/// </summary>
public sealed class OrderLine : Entity<OrderLineId>
{
    /// <summary>
    /// For the persistence layer only (it cannot pass a <see cref="Money"/> through a constructor parameter, because Money is
    /// stored as columns of the line, not as a scalar). Private, so domain code and callers cannot reach it, and the
    /// properties are overwritten from the database straight after. One of the compromises listed in
    /// docs/05-infrastructure/persistence-ignorance-and-ef-mapping.md.
    /// </summary>
    private OrderLine()
        : base(default)
    {
        Sku = null!;
        ProductName = null!;
        UnitPrice = null!;
        Quantity = null!;
    }

    internal OrderLine(OrderLineId id, ProductId productId, Sku sku, string productName, Money unitPrice, Quantity quantity)
        : base(id)
    {
        ProductId = productId;
        Sku = sku;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    public ProductId ProductId { get; }

    public Sku Sku { get; }

    /// <summary>Name at the time the line was added (snapshot, not a live catalog lookup).</summary>
    public string ProductName { get; }

    /// <summary>Price at the time the line was added (INV-ORD-08).</summary>
    public Money UnitPrice { get; }

    public Quantity Quantity { get; private set; }

    /// <summary>Derived, never stored independently (INV-ORD-11).</summary>
    public Money LineTotal => UnitPrice.Multiply(Quantity);

    internal void ChangeQuantity(Quantity quantity)
    {
        Quantity = quantity;
    }
}
