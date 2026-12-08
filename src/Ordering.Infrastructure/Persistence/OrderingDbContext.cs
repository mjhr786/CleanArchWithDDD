using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Ordering.Application.Messaging;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Persistence.Configurations;
using Ordering.Infrastructure.Persistence.Idempotency;
using Ordering.Infrastructure.Persistence.Inbox;
using Ordering.Infrastructure.Persistence.Outbox;
using Ordering.Infrastructure.Persistence.SqliteSpecific;

namespace Ordering.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work for the Ordering context. A DbContext IS a unit of work already (it tracks changes and saves
/// them in one transaction), so we do not wrap it in another abstraction: <see cref="Repositories.EfUnitOfWork"/> only
/// adapts it to the Application's port (docs/05-infrastructure/repository-and-unit-of-work.md).
/// <para>
/// <b>SaveChangesAsync is where three cross-cutting rules happen, in this order:</b>
/// (1) the domain events of every tracked aggregate root are dispatched to their in-process handlers BEFORE anything is
/// written, so whatever the handlers add (an outbox row) is saved by the SAME SaveChanges, in the same transaction;
/// (2) the persistence-only columns are stamped (CreatedAt, the concurrency Version);
/// (3) one SaveChanges writes aggregates and outbox rows together, all or nothing
/// (docs/08-decision-records/adr-0010-domain-events-dispatched-before-commit.md).
/// </para>
/// Provider-neutral on purpose: the one provider-specific thing it calls is <c>SqliteSpecific</c>.
/// </summary>
public sealed class OrderingDbContext(
    DbContextOptions<OrderingDbContext> options,
    IDomainEventDispatcher domainEventDispatcher,
    IClock clock) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public DbSet<OrderFulfillmentState> FulfillmentStates => Set<OrderFulfillmentState>();

    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        SqliteModelConventions.Configure(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderingDbContext).Assembly);
        SqliteModelConventions.AddVersionTokens(modelBuilder);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();

        var roots = ChangeTracker.Entries<IAggregateRoot>().Select(entry => entry.Entity).ToList();
        var domainEvents = roots.SelectMany(root => root.DomainEvents).ToList();
        if (domainEvents.Count > 0)
        {
            // A handler that throws aborts the save: nothing has been written yet, so nothing needs undoing.
            await domainEventDispatcher.DispatchAsync(domainEvents, cancellationToken);
        }

        // Handlers may have added entities (outbox rows), so look again before stamping and versioning.
        ChangeTracker.DetectChanges();
        StampCreationTime();
        SqliteVersionTokens.Bump(ChangeTracker);

        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);

        // Only now are the events "done": a failed save leaves them on the aggregates (the request's scope is thrown away anyway).
        foreach (var root in roots)
        {
            root.ClearDomainEvents();
        }

        return saved;
    }

    /// <summary>
    /// The synchronous overload would skip the event dispatch and silently break the outbox guarantee, so it is closed off.
    /// The mistake then shows up in the first test run instead of in production.
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync: domain events are dispatched asynchronously inside the save.");

    private void StampCreationTime()
    {
        foreach (var entry in ChangeTracker.Entries<Order>().Where(entry => entry.State == EntityState.Added))
        {
            entry.Property(OrderConfiguration.CreatedAtProperty).CurrentValue = clock.UtcNow;
        }
    }
}
