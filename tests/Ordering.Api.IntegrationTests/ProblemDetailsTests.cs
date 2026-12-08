using System.Net;
using System.Net.Http.Json;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// One scenario per business rule, over real HTTP. Every one asserts the same things: status, problem type, domain error code
/// and correlation id (see <see cref="ApiTestBase.AssertProblemAsync"/>). The invariant ids are in
/// docs/01-strategic-design/aggregates-and-invariants.md.
/// </summary>
public class ProblemDetailsTests : ApiTestBase
{
    [Fact]
    public async Task INV_ORD_01_submitting_an_order_without_lines_is_422_EmptyOrder()
    {
        var orderId = await CreateOrderAsync();
        await SetAddressAsync(orderId);

        var response = await PostAsync($"{Base}/{orderId}/submit");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "EmptyOrder");
    }

    [Fact]
    public async Task INV_ORD_02_a_quantity_of_zero_is_422_InvalidQuantity()
    {
        var orderId = await CreateOrderAsync();

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = TShirt, quantity = 0 });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "InvalidQuantity");
    }

    [Fact]
    public async Task INV_ORD_03_mixing_currencies_is_422_CurrencyMismatch()
    {
        var orderId = await CreateOrderAsync();
        await AddLineAsync(orderId, TShirt, 1);

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = EuroBook, quantity = 1 });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "CurrencyMismatch");
    }

    [Fact]
    public async Task INV_ORD_04_a_total_over_the_limit_is_422_OrderLimitExceeded()
    {
        var orderId = await CreateOrderAsync();

        // The default limit is 10000: 1200 mugs at 8.50 = 10200.
        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = Mug, quantity = 1200 });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "OrderLimitExceeded");
    }

    [Fact]
    public async Task INV_ORD_05_changing_a_submitted_order_is_409_OrderNotEditable()
    {
        var orderId = await CreateReadyOrderAsync();
        await PostAsync($"{Base}/{orderId}/submit");

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = Mug, quantity = 1 });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "OrderNotEditable");
    }

    [Fact]
    public async Task INV_ORD_13_shipping_before_confirming_is_409_InvalidStateTransition()
    {
        var orderId = await CreateReadyOrderAsync();
        await PostAsync($"{Base}/{orderId}/submit");

        var response = await PostAsync($"{Base}/{orderId}/ship");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "InvalidStateTransition");
    }

    [Fact]
    public async Task INV_ORD_07_cancelling_a_shipped_order_is_a_409()
    {
        var orderId = await CreateReadyOrderAsync();
        await PostAsync($"{Base}/{orderId}/submit");
        await PostAsync($"{Base}/{orderId}/confirm");
        await PostAsync($"{Base}/{orderId}/ship");

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/cancel", new { reason = "changed my mind" });

        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict, "OrderAlreadyShipped");
        problem.GetProperty("detail").GetString().Should().Contain("shipped");
    }

    [Fact]
    public async Task INV_ORD_07_cancelling_without_a_reason_is_422_CancellationReasonRequired()
    {
        var orderId = await CreateReadyOrderAsync();

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/cancel", new { reason = " " });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "CancellationReasonRequired");
    }

    [Fact]
    public async Task INV_ORD_09_adding_the_same_product_twice_is_409_DuplicateSku()
    {
        var orderId = await CreateOrderAsync();
        await AddLineAsync(orderId, TShirt, 1);

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = TShirt, quantity = 1 });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "DuplicateSku");
    }

    [Fact]
    public async Task INV_ORD_10_submitting_without_an_address_is_422_ShippingAddressRequired()
    {
        var orderId = await CreateOrderAsync();
        await AddLineAsync(orderId, TShirt, 1);

        var response = await PostAsync($"{Base}/{orderId}/submit");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "ShippingAddressRequired");
    }

    [Fact]
    public async Task An_unknown_order_is_404_OrderNotFound()
    {
        var response = await Client.GetAsync($"{Base}/{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "OrderNotFound");
    }

    [Fact]
    public async Task An_unknown_product_is_422_ProductNotFound()
    {
        var orderId = await CreateOrderAsync();

        var response = await Client.PostAsJsonAsync($"{Base}/{orderId}/lines", new { productId = Guid.NewGuid(), quantity = 1 });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "ProductNotFound");
    }

    [Fact]
    public async Task The_callers_correlation_id_comes_back_in_the_header_and_in_the_problem()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/{Guid.NewGuid()}");
        request.Headers.Add("X-Correlation-ID", "support-ticket-4711");

        var response = await Client.SendAsync(request);

        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound, "OrderNotFound");
        problem.GetProperty("correlationId").GetString().Should().Be("support-ticket-4711");
    }

    [Fact]
    public async Task An_unsafe_correlation_id_is_replaced_not_trusted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Base}/{Guid.NewGuid()}");
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", "bad value with spaces <script>");

        var response = await Client.SendAsync(request);

        var problem = await AssertProblemAsync(response, HttpStatusCode.NotFound, "OrderNotFound");
        problem.GetProperty("correlationId").GetString().Should().NotContain("<").And.NotContain(" ");
    }

    [Fact]
    public async Task An_unknown_route_gets_the_same_problem_shape()
    {
        var response = await Client.GetAsync("/api/v1/nothing-here");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await ReadAsync(response);
        problem.GetProperty("correlationId").GetString().Should().NotBeNullOrWhiteSpace();
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task An_unexpected_exception_is_a_500_that_leaks_nothing()
    {
        var orderId = await CreateReadyOrderAsync();
        Factory.Faults.ThrowOnSubmit = true;

        var response = await PostAsync($"{Base}/{orderId}/submit");

        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "Unexpected");
        var raw = problem.GetRawText();
        raw.Should().NotContain("secret-internal-detail").And.NotContain("InvalidOperationException").And.NotContain(" at Ordering.");
        (await OutboxCountAsync()).Should().Be(0, "the failed command rolled back, including its outbox row");
    }
}
