using Ordering.Application.Errors;
using Ordering.Application.Fulfillment;
using Shared.Contracts.Ordering;
using Ordering.Application.Orders.Dtos;
using Ordering.Application.Orders.EventHandlers;
using Ordering.Application.Orders.Queries;
using Ordering.Application.UnitTests.Support;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.Shared;

namespace Ordering.Application.UnitTests.Orders;

public class QueryAndEventHandlerTests
{
    // ---- Queries: read model only ------------------------------------------------------------------------------

    [Fact]
    public async Task GetOrderById_returns_the_dto_from_the_read_model()
    {
        var reads = new FakeReadRepository();
        var dto = new OrderDto(Guid.NewGuid(), Guid.NewGuid(), "Draft", null, 0m, null, null, []);
        reads.Seed(dto);

        var result = await new GetOrderByIdQueryHandler(reads).HandleAsync(new GetOrderByIdQuery(dto.Id), CancellationToken.None);

        result.Value.Should().BeSameAs(dto);
    }

    [Fact]
    public async Task GetOrderById_for_an_unknown_order_fails_with_OrderNotFound()
    {
        var result = await new GetOrderByIdQueryHandler(new FakeReadRepository())
            .HandleAsync(new GetOrderByIdQuery(Guid.NewGuid()), CancellationToken.None);

        result.FailureOf().Should().Be(ApplicationErrors.OrderNotFound);
    }

    [Fact]
    public async Task ListOrdersForCustomer_passes_paging_to_the_read_model_and_returns_its_page()
    {
        var customerId = Guid.NewGuid();
        var reads = new FakeReadRepository
        {
            PageToReturn = new PagedResult<OrderSummaryDto>([new OrderSummaryDto(Guid.NewGuid(), "Draft", "USD", 10m, 1)], 2, 5, 11),
        };

        var result = await new ListOrdersForCustomerQueryHandler(reads)
            .HandleAsync(new ListOrdersForCustomerQuery(customerId, Page: 2, PageSize: 5), CancellationToken.None);

        reads.LastListRequest.Should().Be((customerId, 2, 5));
        result.Value.Should().BeSameAs(reads.PageToReturn);
        result.Value.TotalPages.Should().Be(3, "11 items at 5 per page is 3 pages");
    }

    [Fact]
    public async Task ListOrdersForCustomer_with_no_orders_is_an_empty_page_not_a_failure()
    {
        var result = await new ListOrdersForCustomerQueryHandler(new FakeReadRepository())
            .HandleAsync(new ListOrdersForCustomerQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Should().BeEmpty();
    }

    private static OrderFulfillmentProcess NewProcess(RecordingPublisher publisher) =>
        new(new InMemoryFulfillmentStates(), new InMemoryOrderRepository(), publisher, new FixedClock());

    // ---- Domain event handlers: translate and publish ----------------------------------------------------------

    [Fact]
    public async Task OrderSubmitted_is_translated_into_an_integration_event_made_of_primitives()
    {
        var publisher = new RecordingPublisher();
        var orderId = OrderId.New();
        var customerId = CustomerId.New();
        var domainEvent = new OrderSubmitted(
            orderId,
            customerId,
            [new SubmittedLine(Sku.Create("sku-1").Value, Quantity.Create(2).Value), new SubmittedLine(Sku.Create("sku-2").Value, Quantity.Create(5).Value)],
            Money.Create(70m, Currency.Eur).Value,
            FixedClock.DefaultNow);

        await new OrderSubmittedEventHandler(NewProcess(publisher)).HandleAsync(domainEvent, CancellationToken.None);

        var published = publisher.Published.Should().ContainSingle().Subject.Should().BeOfType<OrderSubmittedIntegrationEvent>().Subject;
        published.OrderId.Should().Be(orderId.Value);
        published.OccurredOn.Should().Be(FixedClock.DefaultNow);
        published.EventId.Should().NotBeEmpty();
        published.CorrelationId.Should().NotBeEmpty();
        published.Lines.Should().Equal(new OrderedLine("SKU-1", 2), new OrderedLine("SKU-2", 5));
    }

    [Fact]
    public async Task OrderCancelled_is_translated_into_an_integration_event_with_the_reason()
    {
        var publisher = new RecordingPublisher();
        var orderId = OrderId.New();

        await new OrderCancelledEventHandler(NewProcess(publisher))
            .HandleAsync(new OrderCancelled(orderId, "OutOfStock", FixedClock.DefaultNow), CancellationToken.None);

        publisher.Published.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { OrderId = orderId.Value, Reason = "OutOfStock", OccurredOn = FixedClock.DefaultNow },
            options => options.ExcludingMissingMembers());
    }
}
