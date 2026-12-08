using NetArchTest.Rules;

namespace Ordering.Architecture.Tests.Support;

internal static class Violations
{
    /// <summary>Names of the types that broke a NetArchTest rule; empty means the rule holds.</summary>
    public static IReadOnlyList<string> Of(ConditionList rule)
    {
        var result = rule.GetResult();
        return result.IsSuccessful
            ? []
            : (result.FailingTypeNames ?? []).ToList();
    }
}
