using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Ordering.Api.IntegrationTests;

public class ValidationTests : ApiTestBase
{
    [Fact]
    public async Task A_malformed_request_is_400_with_a_field_level_errors_dictionary()
    {
        // An empty customer id: the SHAPE is wrong, so it is rejected before any business rule or database call.
        var response = await Client.PostAsJsonAsync(Base, new { customerId = Guid.Empty });

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "ValidationFailed");
        problem.GetProperty("errors").GetProperty("customerId").EnumerateArray().Single().GetString().Should().Contain("must not be empty");
    }

    [Fact]
    public async Task Every_problem_with_the_request_is_reported_at_once()
    {
        var response = await Client.GetAsync($"{Base}?customerId={Guid.Empty}&page=0&pageSize=1000");

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "ValidationFailed");
        var errors = problem.GetProperty("errors");
        errors.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("customerId", "page", "pageSize");
    }

    [Fact]
    public async Task A_body_that_is_not_JSON_is_a_400_problem_not_a_500()
    {
        using var content = new StringContent("{ this is not json", Encoding.UTF8, "application/json");

        var response = await Client.PostAsync(Base, content);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "BadRequest");
    }

    [Fact]
    public async Task An_oversized_idempotency_key_is_a_400()
    {
        var orderId = await CreateReadyOrderAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Base}/{orderId}/submit");
        request.Headers.Add("Idempotency-Key", new string('k', 201));

        var response = await Client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InvalidIdempotencyKey");
    }
}
