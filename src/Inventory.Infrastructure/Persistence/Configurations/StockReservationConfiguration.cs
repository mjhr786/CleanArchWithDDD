using Inventory.Domain.Reservations;
using Inventory.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// Tables <c>StockReservations</c> (one row per order) and <c>ReservationLines</c> (what that order holds). The reservation's
/// id is the order's id, but there is NO foreign key to anything of Ordering: Inventory does not know where that Guid came from.
/// </summary>
internal sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("StockReservations");

        builder.HasKey(reservation => reservation.Id);
        builder.Property(reservation => reservation.Id).HasConversion<ReservationIdConverter>().ValueGeneratedNever().HasColumnName("OrderId");

        builder.Property(reservation => reservation.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(reservation => reservation.Failure).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(reservation => reservation.FailedSku).HasConversion<SkuConverter>().HasMaxLength(32);
        builder.Property(reservation => reservation.CreatedOn).IsRequired();

        builder.OwnsMany(reservation => reservation.Lines, lines =>
        {
            lines.ToTable("ReservationLines");
            lines.WithOwner().HasForeignKey("OrderId");
            lines.Property<int>("Id");
            lines.HasKey("Id");
            lines.Property(line => line.Sku).HasConversion<SkuConverter>().HasMaxLength(32).IsRequired();
            lines.Property(line => line.Quantity).HasConversion<QuantityConverter>().IsRequired();
        });
        builder.Navigation(reservation => reservation.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(reservation => reservation.DomainEvents);
    }
}
