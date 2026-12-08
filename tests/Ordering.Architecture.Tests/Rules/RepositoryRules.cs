using NetArchTest.Rules;
using Ordering.Architecture.Tests.Support;

namespace Ordering.Architecture.Tests.Rules;

internal static class RepositoryRules
{
    /// <summary>
    /// In the Domain a "...Repository" is a PORT: it must be an interface. A class with that name would be an
    /// implementation (queries, DbContext) and belongs in Infrastructure.
    /// </summary>
    public static IReadOnlyList<string> RepositoriesThatAreNotInterfaces(System.Reflection.Assembly assembly, string? inNamespace = null)
    {
        var types = Types.InAssembly(assembly);
        var selected = inNamespace is null
            ? types.That().HaveNameEndingWith("Repository")
            : types.That().ResideInNamespace(inNamespace).And().HaveNameEndingWith("Repository");

        return Violations.Of(selected.Should().BeInterfaces());
    }
}
