using Ordering.Domain.Orders;
using Ordering.Domain.Shared;

namespace Ordering.Domain.UnitTests.Support;

/// <summary>Small helpers so tests can say "10 dollars" instead of building value objects by hand.</summary>
internal static class TestData
{
    /// <summary>A fixed moment: events carry the time we pass in, so tests are deterministic.</summary>
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 30, 0, TimeSpan.Zero);

    /// <summary>A generous limit for tests that are not about the limit.</summary>
    public static readonly OrderLimits GenerousLimit = OrderLimits.Of(1_000_000m);

    public static Money Usd(decimal amount) => Money.Create(amount, Currency.Usd).ShouldSucceed();

    public static Money Eur(decimal amount) => Money.Create(amount, Currency.Eur).ShouldSucceed();

    public static Quantity Qty(int value) => Quantity.Create(value).ShouldSucceed();

    public static Sku SkuOf(string value) => Sku.Create(value).ShouldSucceed();

    public static ShippingAddress SomeAddress() =>
        ShippingAddress.Create("Ada Example", "1 Sample Street", null, "Springfield", "12345", "us").ShouldSucceed();
}
