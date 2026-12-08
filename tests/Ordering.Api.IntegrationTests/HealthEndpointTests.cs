using System.Net;
using System.Net.Http.Json;

namespace Ordering.Api.IntegrationTests;

public class HealthEndpointTests(OrderingApiFactory factory) : IClassFixture<OrderingApiFactory>
{
    private sealed record HealthBody(string Status, bool Database);

    [Fact]
    public async Task Health_returns_200_and_reports_the_database_as_reachable()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>();
        body.Should().Be(new HealthBody("Healthy", true));
    }
}
