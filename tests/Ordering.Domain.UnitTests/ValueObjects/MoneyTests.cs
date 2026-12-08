using Ordering.Domain.Shared;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.ValueObjects;

public class MoneyTests
{
    [Fact]
    public void money_with_the_same_amount_and_currency_is_equal()
    {
        Usd(10m).Should().Be(Usd(10m));
        (Usd(10m) == Usd(10.00m)).Should().BeTrue();
        Usd(10m).GetHashCode().Should().Be(Usd(10m).GetHashCode());
    }

    [Fact]
    public void money_with_a_different_amount_or_currency_is_not_equal()
    {
        Usd(10m).Should().NotBe(Usd(11m));
        Usd(10m).Should().NotBe(Eur(10m), "ten dollars are not ten euros");
    }

    [Fact]
    public void a_negative_amount_is_rejected()
    {
        Money.Create(-0.01m, Currency.Usd).ShouldFailWith(SharedErrors.NegativeAmount);
    }

    [Fact]
    public void amounts_are_rounded_to_two_decimals_away_from_zero()
    {
        Usd(1.005m).Amount.Should().Be(1.01m);
        Usd(1.004m).Amount.Should().Be(1.00m);
    }

    [Fact]
    public void adding_money_in_the_same_currency_sums_the_amounts()
    {
        (Usd(2.50m) + Usd(1.25m)).Should().Be(Usd(3.75m));
    }

    [Fact]
    public void subtracting_money_in_the_same_currency_takes_the_amounts_apart()
    {
        (Usd(5m) - Usd(1.50m)).Should().Be(Usd(3.50m));
    }

    [Fact]
    public void multiplying_by_a_quantity_scales_the_amount()
    {
        Usd(2.50m).Multiply(Qty(4)).Should().Be(Usd(10m));
    }

    [Fact]
    public void multiplying_by_a_rate_rounds_the_result()
    {
        Usd(9.99m).Multiply(0.05m).Should().Be(Usd(0.50m));
    }

    [Fact]
    public void combining_different_currencies_is_a_programming_error_and_throws()
    {
        var add = () => Usd(1m).Add(Eur(1m));
        var subtract = () => Usd(1m).Subtract(Eur(1m));
        var compare = () => Usd(1m).IsGreaterThan(Eur(1m));

        add.Should().Throw<InvalidOperationException>();
        subtract.Should().Throw<InvalidOperationException>();
        compare.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void subtracting_more_than_we_have_throws_because_money_is_never_negative()
    {
        var subtract = () => Usd(1m).Subtract(Usd(2m));

        subtract.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void zero_is_money_with_no_amount()
    {
        Money.Zero(Currency.Usd).Should().Be(Usd(0m));
    }
}
