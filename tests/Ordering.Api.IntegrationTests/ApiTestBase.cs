using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ordering.Infrastructure.Seeding;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// One fresh host (and so one fresh in-memory database, outbox and clock) PER TEST: tests cannot influence each other and can
/// count rows without caring what other tests did. Hosting costs a few milliseconds; flaky tests cost days.
/// </summary>
public abstract class ApiTestBase : IAsyncLifetime
{
    protected const string Base = "/api/v1/orders";

    protected static readonly Guid CustomerId = DemoDataSeeder.DemoCustomerId;
    protected static readonly Guid TShirt = Guid.Parse("11111111-1111-1111-1111-111111111111");   // 19.99 USD
    protected static readonly Guid Mug = Guid.Parse("22222222-2222-2222-2222-222222222222");      // 8.50 USD
    protected static readonly Guid EuroBook = Guid.Parse("44444444-4444-4444-4444-444444444444"); // 15.00 EUR

    protected OrderingApiFactory Factory { get; private set; } = null!;

    protected HttpClient Client { get; private set; } = null!;

    public Task InitializeAsync()
    {
        Factory = new OrderingApiFactory();
        Client = Factory.CreateClient();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        Factory.Dispose();
        return Task.CompletedTask;
    }

    // ---- small HTTP helpers: they keep the tests readable, and they only speak HTTP and JSON ----

    protected async Task<Guid> CreateOrderAsync()
    {
        var response = await Client.PostAsJsonAsync(Base, new { customerId = CustomerId });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await ReadAsync(response)).GetProperty("orderId").GetGuid();
    }

    protected async Task<Guid> AddLineAsync(Guid orderId, Guid productId, int quantity)
    {
        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId, quantity });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await ReadAsync(response)).GetProperty("lineId").GetGuid();
    }

    protected async Task SetAddressAsync(Guid orderId)
    {
        var response = await Client.PutAsJsonAsync($"{Base}/{orderId}/shipping-address", new
        {
            recipient = "Ada Lovelace",
            line1 = "1 Analytical Way",
            city = "London",
            postalCode = "N1 1AA",
            countryCode = "GB",
        });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    /// <summary>A draft with an address and one T-shirt: ready to submit.</summary>
    protected async Task<Guid> CreateReadyOrderAsync()
    {
        var orderId = await CreateOrderAsync();
        await SetAddressAsync(orderId);
        await AddLineAsync(orderId, TShirt, 1);
        return orderId;
    }

    protected Task<HttpResponseMessage> PostAsync(string path) => Client.PostAsync(path, content: null);

    protected static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    protected async Task<int> OutboxCountAsync() =>
        await Factory.WithDbContextAsync(db => db.OutboxMessages.CountAsync());

    /// <summary>Asserts the RFC 9457 shape every error must have, and returns the body for more checks.</summary>
    protected static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var problem = await ReadAsync(response);
        problem.GetProperty("status").GetInt32().Should().Be((int)status);
        problem.GetProperty("type").GetString().Should().Be($"urn:ordering:error:{code}");
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
        problem.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
        problem.GetProperty("instance").GetString().Should().StartWith("/");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();

        // The correlation id in the body is the one in the header: that is what makes a bug report searchable in the logs.
        var correlationId = problem.GetProperty("correlationId").GetString();
        correlationId.Should().NotBeNullOrWhiteSpace();
        response.Headers.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be(correlationId);
        return problem;
    }
}
