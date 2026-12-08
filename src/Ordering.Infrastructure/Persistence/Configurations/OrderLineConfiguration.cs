using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Persistence.Converters;

namespace Ordering.Infrastructure.Persistence.Configurations;

/// <summary>
/// OrderLine is an entity INSIDE the Order aggregate: it has a table, but no DbSet and no repository of its own. The
/// only way to reach it is through its order (the foreign key "OrderId" is a shadow property, so the Domain class
/// does not carry a back-reference).
/// </summary>
internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("OrderLines");

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).HasConversion<OrderLineIdConverter>().ValueGeneratedNever();

        builder.Property(line => line.ProductId).HasConversion<ProductIdConverter>().IsRequired();
        builder.Property(line => line.Sku).HasConversion<SkuConverter>().HasMaxLength(32).IsRequired();
        builder.Property(line => line.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(line => line.Quantity).HasConversion<QuantityConverter>().IsRequired();

        // Money is two columns on the line. The Amount column's storage format (decimal) is decided by the provider-specific
        // convention, not here.
        builder.OwnsOne(line => line.UnitPrice, money =>
        {
            money.Property(m => m.Amount).HasColumnName("UnitPriceAmount").IsRequired();
            money.Property(m => m.Currency).HasColumnName("UnitPriceCurrency").HasConversion<CurrencyConverter>().HasMaxLength(3).IsRequired();
        });
        builder.Navigation(line => line.UnitPrice).IsRequired();

        builder.Ignore(line => line.LineTotal);
    }
}
