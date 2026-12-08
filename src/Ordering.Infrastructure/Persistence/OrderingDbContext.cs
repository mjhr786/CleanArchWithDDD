using Microsoft.EntityFrameworkCore;

namespace Ordering.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work for the Ordering context. Provider-neutral on purpose:
/// nothing in this class knows which database is behind it. Provider choice happens in
/// <c>Persistence/SqliteSpecific</c>.
/// Entity mappings are added as IEntityTypeConfiguration classes in this assembly.
/// </summary>
public sealed class OrderingDbContext(DbContextOptions<OrderingDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderingDbContext).Assembly);
    }
}
