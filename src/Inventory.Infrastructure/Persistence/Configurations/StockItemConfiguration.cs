using Inventory.Domain.Stock;
using Inventory.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations;

/// <summary>Table <c>StockItems</c>: one row per SKU. The SKU IS the primary key; <c>Available</c> is derived and never stored.</summary>
internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> builder)
    {
        builder.ToTable("StockItems");

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasConversion<SkuConverter>().HasMaxLength(32).ValueGeneratedNever().HasColumnName("Sku");

        builder.Property(item => item.OnHand).IsRequired();
        builder.Property(item => item.Reserved).IsRequired();

        builder.Ignore(item => item.Available);
        builder.Ignore(item => item.DomainEvents);
    }
}
