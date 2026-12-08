using System.Net;
using Ordering.Infrastructure.Persistence.Outbox;

namespace Ordering.Api.IntegrationTests;

public class HealthTests : ApiTestBase
{
    private async Task SeedPendingOutboxMessageAsync(TimeSpan age) =>
        await Factory.WithDbContextAsync(async db =>
        {
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                OccurredOn = Factory.Clock.UtcNow - age,
                Type = "OrderSubmitted.v1",
                Payload = "{}",
            });
            await db.SaveChangesAsync();
            return 0;
        });

    [Fact]
    public async Task Liveness_is_200_and_checks_no_dependencies()
    {
        var response = await Client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadAsync(response);
        body.GetProperty("status").GetString().Should().Be("Healthy");
        body.GetProperty("checks").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Readiness_is_Healthy_when_the_database_works_and_the_outbox_is_empty()
    {
        var response = await Client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadAsync(response);
        body.GetProperty("status").GetString().Should().Be("Healthy");
        body.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString())
            .Should().BeEquivalentTo("database", "outbox-lag");
    }

    [Fact]
    public async Task A_fresh_unprocessed_outbox_message_is_still_Healthy()
    {
        await SeedPendingOutboxMessageAsync(TimeSpan.FromSeconds(5));

        var body = await ReadAsync(await Client.GetAsync("/health/ready"));

        body.GetProperty("status").GetString().Should().Be("Healthy");
    }

    [Fact]
    public async Task An_old_unprocessed_outbox_message_makes_readiness_Degraded_but_still_200()
    {
        await SeedPendingOutboxMessageAsync(TimeSpan.FromMinutes(5));

        var response = await Client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "Degraded keeps receiving traffic: the API itself still works");
        var body = await ReadAsync(response);
        body.GetProperty("status").GetString().Should().Be("Degraded");
        body.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "outbox-lag")
            .GetProperty("status").GetString().Should().Be("Degraded");
    }

    [Fact]
    public async Task A_very_old_unprocessed_outbox_message_makes_readiness_Unhealthy_503()
    {
        await SeedPendingOutboxMessageAsync(TimeSpan.FromMinutes(30));

        var response = await Client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await ReadAsync(response)).GetProperty("status").GetString().Should().Be("Unhealthy");
    }

    [Fact]
    public async Task Processing_the_outbox_returns_readiness_to_Healthy()
    {
        var orderId = await CreateReadyOrderAsync();
        await PostAsync($"{Base}/{orderId}/submit");
        Factory.Clock.Advance(TimeSpan.FromMinutes(5));
        (await ReadAsync(await Client.GetAsync("/health/ready"))).GetProperty("status").GetString().Should().Be("Degraded");

        await Factory.ProcessOutboxAsync();

        (await ReadAsync(await Client.GetAsync("/health/ready"))).GetProperty("status").GetString().Should().Be("Healthy");
    }
}
