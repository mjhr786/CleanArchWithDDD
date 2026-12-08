using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Ordering.Application.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Shared;
using Ordering.Infrastructure.AntiCorruption;
using Ordering.Infrastructure.IntegrationTests.Support;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>The anti-corruption layer: the Catalog's vocabulary goes in, only Ordering's own types come out (docs/05-infrastructure/anti-corruption-layer.md).</summary>
public class AntiCorruptionTests
{
    private static readonly Guid ValidId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly CatalogTranslator _translator = new(NullLogger<CatalogTranslator>.Instance);

    private static CatalogProductResponse Response(
        string? id = null, string code = "TSHIRT-BLUE-M", string title = "Blue T-Shirt", long cents = 1999, string currency = "USD", bool active = true) =>
        new(id ?? ValidId.ToString(), code, title, cents, currency, active);

    [Fact]
    public void The_Catalogs_model_is_translated_into_Sku_Money_and_Currency()
    {
        var product = _translator.ToCatalogProduct(Response());

        product.Should().NotBeNull();
        product!.ProductId.Should().Be(new ProductId(ValidId));
        product.Sku.Should().Be(Sku.Create("TSHIRT-BLUE-M").Value);
        product.Name.Should().Be("Blue T-Shirt");
        product.UnitPrice.Should().Be(Money.Create(19.99m, Currency.Usd).Value);
    }

    [Fact]
    public void The_Catalogs_sloppy_casing_is_normalised_by_our_own_Sku_rules()
    {
        _translator.ToCatalogProduct(Response(code: "  tshirt-blue-m "))!.Sku.Value.Should().Be("TSHIRT-BLUE-M");
    }

    [Theory]
    [InlineData("tshirt_blue_m", "USD", 1999, "Blue", "11111111-1111-1111-1111-111111111111", "a code that breaks our SKU format")]
    [InlineData("TSHIRT-BLUE-M", "US", 1999, "Blue", "11111111-1111-1111-1111-111111111111", "a currency that is not a 3-letter ISO code")]
    [InlineData("TSHIRT-BLUE-M", "USD", -5, "Blue", "11111111-1111-1111-1111-111111111111", "a negative price")]
    [InlineData("TSHIRT-BLUE-M", "USD", 1999, " ", "11111111-1111-1111-1111-111111111111", "an empty title")]
    [InlineData("TSHIRT-BLUE-M", "USD", 1999, "Blue", "not-a-guid", "an id that is not a Guid")]
    public void Data_that_cannot_be_expressed_in_our_language_is_stopped_at_the_border(
        string code, string currency, long cents, string title, string id, string why)
    {
        _translator.ToCatalogProduct(Response(id, code, title, cents, currency)).Should().BeNull(why);
    }

    [Fact]
    public void An_inactive_product_is_not_available_to_Ordering()
    {
        _translator.ToCatalogProduct(Response(active: false)).Should().BeNull();
    }

    [Fact]
    public async Task The_price_provider_returns_our_types_for_a_known_product_and_null_for_unknown_or_retired_ones()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var scope = host.NewScope();
        var provider = scope.ServiceProvider.GetRequiredService<ICatalogPriceProvider>();

        var known = await provider.FindAsync(new ProductId(ValidId), CancellationToken.None);
        var unknown = await provider.FindAsync(ProductId.New(), CancellationToken.None);
        var retired = await provider.FindAsync(new ProductId(Guid.Parse("33333333-3333-3333-3333-333333333333")), CancellationToken.None);

        known!.UnitPrice.Amount.Should().Be(19.99m);
        unknown.Should().BeNull();
        retired.Should().BeNull();
    }
}
