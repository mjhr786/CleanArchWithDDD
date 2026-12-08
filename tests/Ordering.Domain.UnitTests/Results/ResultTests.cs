using Ordering.Domain.Results;

namespace Ordering.Domain.UnitTests.Results;

public class ResultTests
{
    private static readonly Error Boom = new("Boom", "Something expected went wrong.");

    [Fact]
    public void a_success_has_no_error()
    {
        var result = Result.Success();

        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        var readError = () => result.Error;
        readError.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void a_failure_carries_its_error()
    {
        var result = Result.Failure(Boom);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(Boom);
    }

    [Fact]
    public void a_successful_result_with_a_value_exposes_the_value()
    {
        Result.Success(42).Value.Should().Be(42);
    }

    [Fact]
    public void reading_the_value_of_a_failure_is_a_bug_and_throws()
    {
        var result = Result.Failure<int>(Boom);

        var read = () => result.Value;

        result.IsFailure.Should().BeTrue();
        read.Should().Throw<InvalidOperationException>().WithMessage("*Boom*");
    }

    [Fact]
    public void a_success_must_carry_a_value()
    {
        var create = () => Result.Success<string>(null!);

        create.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void errors_with_the_same_code_and_text_are_equal()
    {
        new Error("A", "b").Should().Be(new Error("A", "b"));
    }
}
