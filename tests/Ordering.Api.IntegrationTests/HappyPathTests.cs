using System.Net;
using System.Net.Http.Json;

namespace Ordering.Api.IntegrationTests;

public class HappyPathTests : ApiTestBase
{
    [Fact]
    public async Task An_order_goes_from_draft_to_shipped_over_HTTP()
    {
        // create
        var created = await Client.PostAsJsonAsync(Base, new { customerId = CustomerId });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var orderId = (await ReadAsync(created)).GetProperty("orderId").GetGuid();
        created.Headers.Location!.ToString().Should().Be($"{Base}/{orderId}");

        // add lines, change a quantity
        var tshirtLine = await AddLineAsync(orderId, TShirt, 1);
        await AddLineAsync(orderId, Mug, 1);
        var changed = await Client.PutAsJsonAsync($"{Base}/{orderId}/lines/{tshirtLine}/quantity", new { quantity = 2 });
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await SetAddressAsync(orderId);

        // submit, confirm, ship: each returns the order in its new status
        var submitted = await PostAsync($"{Base}/{orderId}/submit");
        submitted.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(submitted)).GetProperty("status").GetString().Should().Be("Submitted");

        var confirmed = await PostAsync($"{Base}/{orderId}/confirm");
        (await ReadAsync(confirmed)).GetProperty("status").GetString().Should().Be("Confirmed");

        var shipped = await PostAsync($"{Base}/{orderId}/ship");
        shipped.StatusCode.Should().Be(HttpStatusCode.OK);

        // read it back
        var read = await Client.GetAsync($"{Base}/{orderId}");
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        var order = await ReadAsync(read);
        order.GetProperty("id").GetGuid().Should().Be(orderId);
        order.GetProperty("customerId").GetGuid().Should().Be(CustomerId);
        order.GetProperty("status").GetString().Should().Be("Shipped");
        order.GetProperty("currency").GetString().Should().Be("USD");
        order.GetProperty("total").GetDecimal().Should().Be(19.99m * 2 + 8.50m);
        order.GetProperty("shippingAddress").GetProperty("city").GetString().Should().Be("London");
        var lines = order.GetProperty("lines").EnumerateArray().ToList();
        lines.Should().HaveCount(2);
        lines.Single(line => line.GetProperty("sku").GetString() == "TSHIRT-BLUE-M").GetProperty("quantity").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task The_customers_orders_are_listed_newest_first_with_paging_info()
    {
        await CreateOrderAsync();
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var newest = await CreateOrderAsync();

        var response = await Client.GetAsync($"{Base}?customerId={CustomerId}&page=1&pageSize=1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page = await ReadAsync(response);
        page.GetProperty("totalCount").GetInt32().Should().Be(2);
        page.GetProperty("totalPages").GetInt32().Should().Be(2);
        page.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().Should().Be(newest);
    }

    [Fact]
    public async Task Submitting_writes_one_integration_event_to_the_outbox_and_the_processor_publishes_it()
    {
        var orderId = await CreateReadyOrderAsync();

        await PostAsync($"{Base}/{orderId}/submit");

        (await OutboxCountAsync()).Should().Be(1);
        (await Factory.ProcessOutboxAsync()).Should().Be(1);
        (await Factory.ProcessOutboxAsync()).Should().Be(0);
    }
}
