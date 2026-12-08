using System.Reflection;
using System.Text.Json;

namespace Ordering.Api.IntegrationTests;

/// <summary>The Api speaks in its own contracts. No Domain type (OrderId, Money, Sku, ...) may leak into a response body or the OpenAPI document.</summary>
public class ContractExposureTests : ApiTestBase
{
    private static readonly Assembly DomainAssembly = typeof(Ordering.Domain.Orders.Order).Assembly;

    [Fact]
    public void Contract_types_only_use_primitives_and_other_contract_types()
    {
        var contracts = typeof(Program).Assembly.GetTypes().Where(type => type.Namespace == "Ordering.Api.Contracts").ToList();
        contracts.Should().NotBeEmpty();

        foreach (var property in contracts.SelectMany(type => type.GetProperties()))
        {
            foreach (var used in Flatten(property.PropertyType))
            {
                used.Namespace.Should().NotStartWith("Ordering.Domain", $"{property.DeclaringType!.Name}.{property.Name} must not expose a Domain type");
                used.Namespace.Should().NotStartWith("Ordering.Application", $"{property.DeclaringType.Name}.{property.Name} must not expose an Application DTO");
            }
        }
    }

    [Fact]
    public async Task No_OpenAPI_schema_is_named_after_a_Domain_type()
    {
        var document = JsonDocument.Parse(await Client.GetStringAsync("/openapi/v1.json")).RootElement;
        var schemas = document.GetProperty("components").GetProperty("schemas").EnumerateObject().Select(schema => schema.Name).ToList();
        var domainNames = DomainAssembly.GetTypes().Where(type => type.IsPublic).Select(type => type.Name).ToHashSet();

        schemas.Should().NotBeEmpty();
        schemas.Where(name => domainNames.Contains(name)).Should().BeEmpty();
        schemas.Should().Contain(["OrderResponse", "CreateOrderRequest", "PagedResponseOfOrderSummaryResponse"]);
    }

    [Fact]
    public async Task The_OpenAPI_document_describes_v1_routes_summaries_and_problem_responses()
    {
        var document = JsonDocument.Parse(await Client.GetStringAsync("/openapi/v1.json")).RootElement;
        var paths = document.GetProperty("paths");

        paths.EnumerateObject().Select(path => path.Name).Should().Contain(
            ["/api/v1/orders", "/api/v1/orders/{orderId}", "/api/v1/orders/{orderId}/submit", "/api/v1/orders/{orderId}/lines"]);
        paths.EnumerateObject().Select(path => path.Name).Should().NotContain(name => name.Contains("{version}"));

        var submit = paths.GetProperty("/api/v1/orders/{orderId}/submit").GetProperty("post");
        submit.GetProperty("summary").GetString().Should().NotBeNullOrWhiteSpace();
        var responses = submit.GetProperty("responses").EnumerateObject().Select(response => response.Name).ToList();
        responses.Should().Contain(["200", "400", "404", "409", "422", "500"]);
        submit.GetProperty("parameters").EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString())
            .Should().NotContain("version");
    }

    [Fact]
    public async Task A_response_body_contains_plain_JSON_values_not_wrapped_domain_objects()
    {
        var orderId = await CreateReadyOrderAsync();

        var order = await ReadAsync(await Client.GetAsync($"{Base}/{orderId}"));

        // A leaked OrderId/Money would serialize as an object ({"value": ...}); ours are plain strings and numbers.
        order.GetProperty("id").ValueKind.Should().Be(JsonValueKind.String);
        order.GetProperty("total").ValueKind.Should().Be(JsonValueKind.Number);
        order.GetProperty("lines").EnumerateArray().First().GetProperty("sku").ValueKind.Should().Be(JsonValueKind.String);
        order.GetProperty("lines").EnumerateArray().First().GetProperty("unitPrice").ValueKind.Should().Be(JsonValueKind.Number);
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        if (type.IsGenericType)
        {
            yield return type.GetGenericTypeDefinition();
            foreach (var argument in type.GetGenericArguments().SelectMany(Flatten))
            {
                yield return argument;
            }
        }
        else
        {
            yield return Nullable.GetUnderlyingType(type) ?? type;
        }
    }
}
