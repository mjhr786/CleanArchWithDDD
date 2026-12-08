using Inventory.Domain.Reservations;
using Inventory.Domain.Stock;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Inventory.Infrastructure.Persistence.Converters;

// Provider-NEUTRAL converters: a domain type becomes a plain value any database can store. Reading goes through the factory,
// so stored data is re-validated and corrupt rows fail loudly.

internal sealed class SkuConverter : ValueConverter<Sku, string>
{
    public SkuConverter()
        : base(sku => sku.Value, value => Sku.Create(value).Value)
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

internal sealed class ReservationIdConverter : ValueConverter<ReservationId, Guid>
{
    public ReservationIdConverter()
        : base(id => id.Value, value => new ReservationId(value))
    {
    }
}
