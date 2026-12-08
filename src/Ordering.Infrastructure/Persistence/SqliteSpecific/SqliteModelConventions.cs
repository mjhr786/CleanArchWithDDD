using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Ordering.Domain.Abstractions;

namespace Ordering.Infrastructure.Persistence.SqliteSpecific;

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// Everything the model needs ONLY because SQLite is the database: how <c>decimal</c> and <c>DateTimeOffset</c> are stored,
/// and the application-managed concurrency token. The entity configurations in <c>Persistence/Configurations</c> stay
/// provider-neutral; they never mention these converters. To move to PostgreSQL or SQL Server you delete or replace this
/// class (see docs/05-infrastructure/sqlite-vs-production-database.md).
/// </summary>
internal static class SqliteModelConventions
{
    /// <summary>The name of the shadow property that carries the optimistic-concurrency version (it is not in the Domain model).</summary>
    public const string VersionProperty = "Version";

    /// <summary>Applies a storage rule to EVERY property of a CLR type, so no configuration can forget it.</summary>
    public static void Configure(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<decimal>().HaveConversion<SqliteDecimalConverter>();
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<SqliteDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<SqliteNullableDateTimeOffsetConverter>();
    }

    /// <summary>
    /// SQLite has no <c>rowversion</c> (SQL Server) and no <c>xmin</c> (PostgreSQL), so every aggregate root gets an
    /// integer shadow column that the application bumps itself (<see cref="SqliteVersionTokens"/>).
    /// A SHADOW property keeps the Domain class free of a persistence field.
    /// </summary>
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
/// <summary>
/// decimal &lt;-&gt; integer count of the smallest unit (cents, scale 2). Why: SQLite has no decimal type. EF Core would store a
/// decimal as TEXT, and SQLite then compares and sorts it as TEXT ("9.00" &gt; "10.00") and cannot SUM it. An INTEGER column
/// sorts, compares and sums exactly, so ORDER BY / WHERE / SUM on money become safe. The scale (2) matches
/// <see cref="Ordering.Domain.Shared.Money"/>, which rounds to 2 decimals. A value with more places throws instead of being truncated silently.
/// </summary>
internal sealed class SqliteDecimalConverter : ValueConverter<decimal, long>
{
    private const decimal Scale = 100m;

    public SqliteDecimalConverter()
        : base(amount => ToMinorUnits(amount), minor => minor / Scale)
    {
    }

    private static long ToMinorUnits(decimal amount)
    {
        var scaled = amount * Scale;
        if (scaled != decimal.Truncate(scaled))
        {
            throw new InvalidOperationException($"{amount} has more than 2 decimal places and would lose precision in the database.");
        }

        return (long)scaled;
    }
}

// PROVIDER-SPECIFIC (SQLite)
/// <summary>
/// DateTimeOffset &lt;-&gt; UTC ticks (INTEGER). Why: SQLite has no date type; the provider's default is TEXT, which cannot be
/// ordered or compared reliably across offsets and which EF refuses to translate in ORDER BY. UTC ticks are an exact,
/// sortable integer. The offset is dropped on purpose: we store INSTANTS, and the clock port only ever yields UTC.
/// </summary>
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
