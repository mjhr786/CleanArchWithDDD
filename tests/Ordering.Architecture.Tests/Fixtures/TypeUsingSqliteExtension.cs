using Microsoft.EntityFrameworkCore;

namespace Ordering.Architecture.Tests.Fixtures;

/// <summary>
/// DELIBERATELY WRONG. Calls EF's UseSqlite extension, which is declared in the
/// Microsoft.EntityFrameworkCore namespace and therefore invisible to a namespace rule.
/// </summary>
public sealed class TypeUsingSqliteExtension
{
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder builder) =>
        builder.UseSqlite("Data Source=x.db");
}
