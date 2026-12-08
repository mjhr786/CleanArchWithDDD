using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace Ordering.Api.IntegrationTests;

public class IdempotencyTests : ApiTestBase
{
    private Task<HttpResponseMessage> SubmitAsync(Guid orderId, string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Base}/{orderId}/submit");
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return Client.SendAsync(request);
    }

    [Fact]
    public async Task Replaying_a_submit_returns_the_same_response_and_creates_only_one_outbox_message()
    {
        var orderId = await CreateReadyOrderAsync();

        var first = await SubmitAsync(orderId, "key-1");
        var replay = await SubmitAsync(orderId, "key-1");

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await replay.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle().Which.Should().Be("true");
        first.Headers.Contains("Idempotency-Replayed").Should().BeFalse();
        (await OutboxCountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Without_a_key_the_second_submit_is_a_normal_business_conflict()
    {
        var orderId = await CreateReadyOrderAsync();

        await SubmitAsync(orderId, key: null);
        var second = await SubmitAsync(orderId, key: null);

        await AssertProblemAsync(second, HttpStatusCode.Conflict, "InvalidStateTransition");
    }

    [Fact]
    public async Task The_same_key_for_a_different_request_is_rejected_with_422()
    {
        var orderA = await CreateReadyOrderAsync();
        var orderB = await CreateReadyOrderAsync();
        await SubmitAsync(orderA, "shared-key");

        var response = await SubmitAsync(orderB, "shared-key");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "IdempotencyKeyReuse");
        var orderBState = await Client.GetAsync($"{Base}/{orderB}");
        (await ReadAsync(orderBState)).GetProperty("status").GetString().Should().Be("Draft", "the rejected request must not run");
    }

    [Fact]
    public async Task Replaying_a_create_returns_the_same_order_and_Location_and_creates_one_order()
    {
        async Task<HttpResponseMessage> CreateAsync(Guid customer)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Base) { Content = JsonContent.Create(new { customerId = customer }) };
            request.Headers.Add("Idempotency-Key", "create-1");
            return await Client.SendAsync(request);
        }

        var first = await CreateAsync(CustomerId);
        var replay = await CreateAsync(CustomerId);

        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.Location.Should().Be(first.Headers.Location);
        (await replay.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());
        (await Factory.WithDbContextAsync(db => db.Orders.CountAsync())).Should().Be(1);

        var otherBody = await CreateAsync(Guid.NewGuid());
        await AssertProblemAsync(otherBody, HttpStatusCode.UnprocessableEntity, "IdempotencyKeyReuse");
    }

    [Fact]
    public async Task A_failed_request_does_not_burn_the_key_so_the_retry_runs()
    {
        var orderId = await CreateReadyOrderAsync();
        Factory.Faults.ThrowOnSubmit = true;
        var crashed = await SubmitAsync(orderId, "retry-key");
        crashed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        Factory.Faults.ThrowOnSubmit = false;
        var retry = await SubmitAsync(orderId, "retry-key");

        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        retry.Headers.Contains("Idempotency-Replayed").Should().BeFalse("the 500 was not stored as an answer");
    }

    [Fact]
    public async Task A_business_rejection_is_final_and_is_replayed()
    {
        var orderId = await CreateOrderAsync(); // no lines: submit is rejected with 422
        await SetAddressAsync(orderId);

        var first = await SubmitAsync(orderId, "rejected-key");
        await AddLineAsync(orderId, TShirt, 1); // the order is now submittable...
        var replay = await SubmitAsync(orderId, "rejected-key");

        first.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        replay.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "same key = same answer, even though a new request would now succeed");
    }
}
