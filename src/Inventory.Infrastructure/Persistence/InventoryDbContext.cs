using Inventory.Application.Messaging;
using Inventory.Domain.Abstractions;
using Inventory.Domain.Reservations;
using Inventory.Domain.Stock;
using Inventory.Infrastructure.Persistence.Inbox;
using Inventory.Infrastructure.Persistence.Outbox;
using Inventory.Infrastructure.Persistence.SqliteSpecific;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Inventory's OWN unit of work and OWN database. No DbSet here refers to a table of Ordering and vice versa: the two contexts
/// can only meet through messages (docs/07-integration/multi-database-on-sqlite.md).
/// <para>
/// <c>SaveChangesAsync</c> works exactly like Ordering's: (1) dispatch the domain events of every tracked aggregate root BEFORE
/// anything is written, so the handlers' outbox rows join the same save; (2) bump the version tokens; (3) one SaveChanges writes
/// aggregates, the outbox rows and the inbox row together, all or nothing.
/// </para>
/// </summary>
public sealed class InventoryDbContext(
    DbContextOptions<InventoryDbContext> options,
    IDomainEventDispatcher domainEventDispatcher) : DbContext(options)
{
    public DbSet<StockItem> StockItems => Set<StockItem>();

    public DbSet<StockReservation> StockReservations => Set<StockReservation>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        SqliteModelConventions.Configure(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
        SqliteModelConventions.AddVersionTokens(modelBuilder);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();

        var roots = ChangeTracker.Entries<IAggregateRoot>().Select(entry => entry.Entity).ToList();
        var domainEvents = roots.SelectMany(root => root.DomainEvents).ToList();
        if (domainEvents.Count > 0)
        {
            // A handler that throws aborts the save: nothing has been written yet, so there is nothing to undo.
            await domainEventDispatcher.DispatchAsync(domainEvents, cancellationToken);
        }

        ChangeTracker.DetectChanges();
        SqliteVersionTokens.Bump(ChangeTracker);

        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        foreach (var root in roots)
        {
            root.ClearDomainEvents();
        }

        return saved;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync: domain events are dispatched asynchronously inside the save.");
}
