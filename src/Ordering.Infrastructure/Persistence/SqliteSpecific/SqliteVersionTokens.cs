using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Ordering.Domain.Abstractions;

namespace Ordering.Infrastructure.Persistence.SqliteSpecific;

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// The manual optimistic-concurrency token. SQL Server and PostgreSQL maintain a row version for us (<c>rowversion</c>,
/// <c>xmin</c>); SQLite does not, so before every save we bump an integer column ourselves for each aggregate root that
/// changed. EF then writes <c>UPDATE ... SET Version = n+1 WHERE Id = @id AND Version = n</c>; if somebody else got there
/// first the WHERE matches 0 rows and EF throws <see cref="DbUpdateConcurrencyException"/>
/// (docs/05-infrastructure/optimistic-concurrency.md).
/// <para>
/// "Changed" includes a change to anything INSIDE the aggregate: adding, editing or removing an order line bumps the ORDER's
/// version, because the order is the consistency boundary (INV-ORD-11 spans the lines).
/// </para>
/// </summary>
internal static class SqliteVersionTokens
{
    public static void Bump(ChangeTracker changeTracker)
    {
        ArgumentNullException.ThrowIfNull(changeTracker);

        var entries = changeTracker.Entries().ToList();
        var roots = entries.Where(entry => entry.Entity is IAggregateRoot).ToList();
        var toBump = new HashSet<EntityEntry>();

        foreach (var root in roots.Where(root => root.State is EntityState.Modified or EntityState.Deleted))
        {
            toBump.Add(root);
        }

        // A changed child (an order line) makes its root changed too.
        foreach (var child in entries.Where(entry => entry.Entity is not IAggregateRoot && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            foreach (var foreignKey in child.Metadata.GetForeignKeys().Where(fk => typeof(IAggregateRoot).IsAssignableFrom(fk.PrincipalEntityType.ClrType)))
            {
                var key = foreignKey.Properties.Select(property => child.Property(property.Name).CurrentValue).ToArray();
                var principalKey = foreignKey.PrincipalKey.Properties;

                var owner = roots.FirstOrDefault(root =>
                    root.Metadata == foreignKey.PrincipalEntityType
                    && principalKey.Select(property => root.Property(property.Name).CurrentValue).SequenceEqual(key));
                if (owner is not null && owner.State is EntityState.Unchanged or EntityState.Modified)
                {
                    toBump.Add(owner);
                }
            }
        }

        foreach (var root in toBump)
        {
            var version = root.Property(SqliteModelConventions.VersionProperty);
            version.CurrentValue = (int)version.OriginalValue! + 1;
            if (root.State == EntityState.Unchanged)
            {
                version.IsModified = true;
            }
        }

        foreach (var added in roots.Where(root => root.State == EntityState.Added))
        {
            added.Property(SqliteModelConventions.VersionProperty).CurrentValue = 1;
        }
    }
}
