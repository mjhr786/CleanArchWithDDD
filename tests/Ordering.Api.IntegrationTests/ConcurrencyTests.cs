using System.Net;

namespace Ordering.Api.IntegrationTests;

public class ConcurrencyTests : ApiTestBase
{
    [Fact]
    public async Task A_competing_write_between_load_and_save_is_409_ConcurrencyConflict_and_nothing_is_saved()
    {
        var orderId = await CreateReadyOrderAsync();
        Factory.Faults.CompetingWriteOnSubmit = true;

        var response = await PostAsync($"{Base}/{orderId}/submit");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "ConcurrencyConflict");
        Factory.Faults.CompetingWriteOnSubmit = false;

        var order = await ReadAsync(await Client.GetAsync($"{Base}/{orderId}"));
        order.GetProperty("status").GetString().Should().Be("Draft", "the losing write must not have been applied");
        (await OutboxCountAsync()).Should().Be(0, "the outbox row of the losing request rolled back with it");

        // The client's correct reaction is "reload and try again", and that works.
        (await PostAsync($"{Base}/{orderId}/submit")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
