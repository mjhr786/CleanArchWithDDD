using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Inventory.Domain.Abstractions;

namespace Inventory.Infrastructure.Persistence.SqliteSpecific;

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// Everything Inventory's model needs ONLY because SQLite is the database: how <c>DateTimeOffset</c> is stored and the
/// application-managed concurrency token. Inventory stores no money, so unlike Ordering it needs no decimal converter.
/// The entity configurations stay provider-neutral and never mention these types.
/// </summary>
internal static class SqliteModelConventions
{
    public const string VersionProperty = "Version";

    public static void Configure(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<SqliteDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<SqliteNullableDateTimeOffsetConverter>();
    }

    /// <summary>An integer shadow column on every aggregate root, bumped by <see cref="SqliteVersionTokens"/> (SQLite has no rowversion).</summary>
    public static void AddVersionTokens(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(type => typeof(IAggregateRoot).IsAssignableFrom(type.ClrType)))
        {
            EntityTypeBuilder builder = modelBuilder.Entity(entityType.ClrType);
            builder.Property<int>(VersionProperty).IsConcurrencyToken();
        }
    }
}

// PROVIDER-SPECIFIC (SQLite)
/// <summary>DateTimeOffset &lt;-&gt; UTC ticks (INTEGER): sortable and exact. SQLite has no date type (see Ordering's twin of this class).</summary>
internal sealed class SqliteDateTimeOffsetConverter : ValueConverter<DateTimeOffset, long>
{
    public SqliteDateTimeOffsetConverter()
        : base(value => value.UtcTicks, ticks => new DateTimeOffset(ticks, TimeSpan.Zero))
    {
    }
}

// PROVIDER-SPECIFIC (SQLite)
internal sealed class SqliteNullableDateTimeOffsetConverter : ValueConverter<DateTimeOffset?, long?>
{
    public SqliteNullableDateTimeOffsetConverter()
        : base(
            value => value.HasValue ? value.Value.UtcTicks : (long?)null,
            ticks => ticks.HasValue ? new DateTimeOffset(ticks.Value, TimeSpan.Zero) : (DateTimeOffset?)null)
    {
    }
}
