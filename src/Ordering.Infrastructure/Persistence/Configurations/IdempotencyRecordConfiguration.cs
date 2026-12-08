using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Infrastructure.Persistence.Idempotency;

namespace Ordering.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyKeys");

        // The PRIMARY KEY is the unique constraint that settles races (two requests, one key): one INSERT wins, the other fails.
        builder.HasKey(record => record.Key);
        builder.Property(record => record.Key).HasMaxLength(Ordering.Application.Abstractions.IdempotencyLimits.MaxKeyLength).ValueGeneratedNever();
        builder.Property(record => record.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(record => record.ResponseContentType).HasMaxLength(100);
        builder.Property(record => record.ResponseLocation).HasMaxLength(500);
    }
}
