using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using Ordering.Domain.UnitTests.Support;
using static Ordering.Domain.UnitTests.Support.TestData;

namespace Ordering.Domain.UnitTests.ValueObjects;

public class SmallValueObjectTests
{
    [Fact]
    public void quantities_with_the_same_value_are_equal()
    {
        Qty(3).Should().Be(Qty(3));
        Qty(3).Should().NotBe(Qty(4));
    }

    [Fact]
    public void a_sku_is_trimmed_and_upper_cased_so_spelling_variants_are_equal()
    {
        SkuOf("  tshirt-red-m ").Should().Be(SkuOf("TSHIRT-RED-M"));
        SkuOf("tshirt-red-m").Value.Should().Be("TSHIRT-RED-M");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("AB")]
    [InlineData("-LEADING-DASH")]
    [InlineData("has space")]
    [InlineData("under_score")]
    public void a_malformed_sku_is_rejected(string? text)
    {
        Sku.Create(text).ShouldFailWith(SharedErrors.InvalidSku);
    }

    [Fact]
    public void a_currency_is_normalised_to_upper_case()
    {
        Currency.Create("usd").ShouldSucceed().Should().Be(Currency.Usd);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("USDX")]
    [InlineData("U5D")]
    public void a_malformed_currency_is_rejected(string? code)
    {
        Currency.Create(code).ShouldFailWith(SharedErrors.InvalidCurrency);
    }

    [Fact]
    public void shipping_addresses_with_the_same_text_are_equal_and_the_country_is_upper_cased()
    {
        var first = ShippingAddress.Create("Ada Example", "1 Sample Street", null, "Springfield", "12345", "us").ShouldSucceed();
        var second = ShippingAddress.Create(" Ada Example ", "1 Sample Street", "  ", "Springfield", "12345", "US").ShouldSucceed();

        first.Should().Be(second);
        first.CountryCode.Should().Be("US");
        second.Line2.Should().BeNull("a blank optional line is no line");
    }

    [Theory]
    [InlineData(null, "1 St", "City", "123", "US")]
    [InlineData("Ada", " ", "City", "123", "US")]
    [InlineData("Ada", "1 St", "", "123", "US")]
    [InlineData("Ada", "1 St", "City", null, "US")]
    [InlineData("Ada", "1 St", "City", "123", "USA")]
    [InlineData("Ada", "1 St", "City", "123", "1X")]
    public void an_incomplete_shipping_address_is_rejected(string? recipient, string? line1, string? city, string? postalCode, string? country)
    {
        var result = ShippingAddress.Create(recipient, line1, null, city, postalCode, country);

        result.ShouldFailWith("InvalidShippingAddress");
    }

    [Fact]
    public void a_cancellation_reason_is_trimmed_and_equal_by_text()
    {
        CancellationReason.Create("  Changed my mind ").ShouldSucceed().Should().Be(CancellationReason.Create("Changed my mind").ShouldSucceed());
    }

    [Fact]
    public void strongly_typed_ids_are_equal_by_value_and_new_ids_are_unique()
    {
        var guid = Guid.NewGuid();

        new OrderId(guid).Should().Be(new OrderId(guid));
        OrderId.New().Should().NotBe(OrderId.New());
        default(OrderId).IsEmpty.Should().BeTrue();
        OrderId.New().IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void ids_of_different_kinds_cannot_be_mixed_up()
    {
        // A compile-time guarantee, so the test just documents it: the lines below would not compile.
        //   OrderId orderId = CustomerId.New();
        //   order.AddLine(OrderId.New() /* where a ProductId is expected */, ...);
        typeof(OrderId).Should().NotBe(typeof(CustomerId));
        typeof(OrderId).IsValueType.Should().BeTrue();
    }
}
