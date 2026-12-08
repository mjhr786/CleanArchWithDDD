using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Application.Fulfillment;
using Ordering.Infrastructure.Persistence.Converters;

namespace Ordering.Infrastructure.Persistence.Configurations;

/// <summary>Table <c>OrderFulfillmentState</c>: orderId, status, startedOn, lastUpdatedOn (+ the correlation id and the Version token).</summary>
internal sealed class OrderFulfillmentStateConfiguration : IEntityTypeConfiguration<OrderFulfillmentState>
{
    public void Configure(EntityTypeBuilder<OrderFulfillmentState> builder)
    {
        builder.ToTable("OrderFulfillmentState");

        builder.HasKey(state => state.Id);
        builder.Property(state => state.Id).HasConversion<OrderIdConverter>().ValueGeneratedNever().HasColumnName("OrderId");

        builder.Property(state => state.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(state => state.CorrelationId).IsRequired();
        builder.Property(state => state.StartedOn).IsRequired();
        builder.Property(state => state.LastUpdatedOn).IsRequired();

        // The timeout job's query: "still waiting, oldest first".
        builder.HasIndex(state => new { state.Status, state.StartedOn });

        builder.Ignore(state => state.IsAwaitingReservation);
        builder.Ignore(state => state.DomainEvents);
    }
}
