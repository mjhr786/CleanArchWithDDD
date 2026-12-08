using FluentAssertions;
using Ordering.Domain.Results;

namespace Ordering.Domain.UnitTests.Support;

internal static class ResultAssertions
{
    /// <summary>Asserts success and returns the value, for set-up code and "given" steps.</summary>
    public static T ShouldSucceed<T>(this Result<T> result)
    {
        result.IsSuccess.Should().BeTrue("expected success but got: {0}", result.IsFailure ? result.Error.ToString() : "n/a");
        return result.Value;
    }

    public static void ShouldSucceed(this Result result) =>
        result.IsSuccess.Should().BeTrue("expected success but got: {0}", result.IsFailure ? result.Error.ToString() : "n/a");

    /// <summary>Asserts a failure with this error code (the code is the stable part of an Error).</summary>
    public static void ShouldFailWith(this Result result, Error expected)
    {
        result.IsFailure.Should().BeTrue("expected failure {0}", expected.Code);
        result.Error.Code.Should().Be(expected.Code);
    }

    public static void ShouldFailWith(this Result result, string expectedCode)
    {
        result.IsFailure.Should().BeTrue("expected failure {0}", expectedCode);
        result.Error.Code.Should().Be(expectedCode);
    }
}
