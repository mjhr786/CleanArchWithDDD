using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;

namespace Ordering.Infrastructure.Persistence.Converters;

// Provider-NEUTRAL converters: they turn a domain type into a plain value any database can store.
// Provider-specific storage rules (decimal, DateTimeOffset) live in SqliteSpecific instead.

// ---- Strongly typed ids: one Guid column each -----------------------------------------------------------------------

internal sealed class OrderIdConverter : ValueConverter<OrderId, Guid>
{
    public OrderIdConverter()
        : base(id => id.Value, value => new OrderId(value))
    {
    }
}

internal sealed class OrderLineIdConverter : ValueConverter<OrderLineId, Guid>
{
    public OrderLineIdConverter()
        : base(id => id.Value, value => new OrderLineId(value))
    {
    }
}

internal sealed class ProductIdConverter : ValueConverter<ProductId, Guid>
{
    public ProductIdConverter()
        : base(id => id.Value, value => new ProductId(value))
    {
    }
}

internal sealed class CustomerIdConverter : ValueConverter<CustomerId, Guid>
{
    public CustomerIdConverter()
        : base(id => id.Value, value => new CustomerId(value))
    {
    }
}

// ---- Value objects with ONE scalar inside: one column each ------------------------------------------------------------
// Reading goes through the factory (Create), so stored data is re-validated. A row that breaks a rule throws on load
// (Result.Value on a failure), which is what we want: corrupt data should be loud, not silently loaded.

internal sealed class SkuConverter : ValueConverter<Sku, string>
{
    public SkuConverter()
        : base(sku => sku.Value, value => Sku.Create(value).Value)
    {
    }
}

internal sealed class CurrencyConverter : ValueConverter<Currency, string>
{
    public CurrencyConverter()
        : base(currency => currency.Code, value => Currency.Create(value).Value)
    {
    }
}

internal sealed class QuantityConverter : ValueConverter<Quantity, int>
{
    public QuantityConverter()
        : base(quantity => quantity.Value, value => Quantity.Create(value).Value)
    {
    }
}

internal sealed class CancellationReasonConverter : ValueConverter<CancellationReason, string>
{
    public CancellationReasonConverter()
        : base(reason => reason.Text, value => CancellationReason.Create(value).Value)
    {
    }
}
