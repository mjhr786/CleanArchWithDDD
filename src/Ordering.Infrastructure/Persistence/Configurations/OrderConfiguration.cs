using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Persistence.Converters;

namespace Ordering.Infrastructure.Persistence.Configurations;

/// <summary>
/// How the Order aggregate (root + lines + address) maps to tables, WITHOUT touching the Domain class: no attributes there,
/// no EF types there. Every compromise this mapping forces is listed in
/// docs/05-infrastructure/persistence-ignorance-and-ef-mapping.md.
/// </summary>
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public const string CreatedAtProperty = "CreatedAt";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");

        // The id is created by the domain (OrderId.New()), never by the database. ValueGeneratedNever matters: without it EF
        // treats an entity with a non-empty Guid key as "already exists" and issues an UPDATE instead of an INSERT.
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).HasConversion<OrderIdConverter>().ValueGeneratedNever();

        builder.Property(order => order.CustomerId).HasConversion<CustomerIdConverter>().IsRequired();
        builder.HasIndex(order => order.CustomerId);

        // Stored as TEXT ("Submitted"), not as the enum's number: readable in any SQL tool, and reordering or inserting an
        // enum member can never silently change the meaning of existing rows. Cost: a few bytes and a typo risk that
        // the converter removes, because only valid names can be written.
        builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.Property(order => order.CancellationReason).HasConversion<CancellationReasonConverter>().HasMaxLength(CancellationReason.MaxLength);

        // Not part of the Domain model: the persistence layer stamps it when the order is first saved (OrderingDbContext)
        // so the read side has something meaningful and sortable to order by.
        builder.Property<DateTimeOffset>(CreatedAtProperty);

        // A value object with several fields becomes columns of the same row (ShippingAddress_Recipient, ...).
        builder.OwnsOne(order => order.ShippingAddress, address =>
        {
            address.Property(a => a.Recipient).HasMaxLength(100);
            address.Property(a => a.Line1).HasMaxLength(100);
            address.Property(a => a.Line2).HasMaxLength(100);
            address.Property(a => a.City).HasMaxLength(100);
            address.Property(a => a.PostalCode).HasMaxLength(100);
            address.Property(a => a.CountryCode).HasMaxLength(2);
        });

        // The lines live in a private List<OrderLine> field behind a read-only property: tell EF to use the FIELD, so it
        // can fill the list when loading without any public Add method.
        builder.HasMany(order => order.Lines)
            .WithOne()
            .HasForeignKey("OrderId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);

        // Derived or in-memory only: never stored (INV-ORD-03, INV-ORD-11 say there must be no second copy).
        builder.Ignore(order => order.Currency);
        builder.Ignore(order => order.Total);
        builder.Ignore(order => order.DomainEvents);
    }
}
