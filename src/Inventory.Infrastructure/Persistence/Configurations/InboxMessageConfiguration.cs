using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Inventory.Infrastructure.Persistence.Inbox;

namespace Inventory.Infrastructure.Persistence.Configurations;

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("InboxMessages");

        // THE unique constraint: a primary key IS a unique constraint. Two consumers racing on the same message id cannot both
        // commit, and the loser's whole transaction (its business changes too) rolls back.
        builder.HasKey(message => message.MessageId);
        builder.Property(message => message.MessageId).ValueGeneratedNever();
        builder.Property(message => message.Type).HasMaxLength(100).IsRequired();
    }
}
