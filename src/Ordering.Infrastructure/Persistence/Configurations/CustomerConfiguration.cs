using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Customers;
using Ordering.Infrastructure.Persistence.Converters;

namespace Ordering.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).HasConversion<CustomerIdConverter>().ValueGeneratedNever();

        builder.Property(customer => customer.DisplayName).HasMaxLength(100).IsRequired();
        builder.Property(customer => customer.Tier).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.Ignore(customer => customer.DomainEvents);
    }
}
