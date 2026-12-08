using Integration.Tests.Support;
using Inventory.Domain.Reservations;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Fulfillment;
using Shared.Contracts.Inventory;
using Shared.Contracts.Ordering;
using InventoryMessaging = Inventory.Application.Messaging;

namespace Integration.Tests;

/// <summary>
/// At-least-once delivery means duplicates and crashes are NORMAL. These tests replay messages and kill handlers at the worst
/// moment and check that the inbox (same transaction as the handler's changes) keeps both contexts consistent
/// (docs/07-integration/inbox-idempotency.md).
/// </summary>
public class InboxAndDeliveryTests : FlowTestBase
{
    private async Task<(Guid OrderId, OrderSubmittedIntegrationEvent Submitted, StockReservedIntegrationEvent Reserved)> ConfirmedOrderAsync()
    {
        await StockAsync(Tshirt, 10);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));
        await Factory.DrainAsync();
        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        return (
            orderId,
            Factory.Bus.Published.OfType<OrderSubmittedIntegrationEvent>().Single(),
            Factory.Bus.Published.OfType<StockReservedIntegrationEvent>().Single());
    }

    [Fact]
    public async Task A_duplicate_OrderSubmitted_reserves_the_stock_only_once()
    {
        var (orderId, submitted, _) = await ConfirmedOrderAsync();
        var inboxBefore = await InventoryInboxCountAsync();

        await Factory.Bus.PublishAsync(submitted, CancellationToken.None); // the very same message, delivered again
        await Factory.DrainAsync();

        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(2, "not 4");
        (await InventoryInboxCountAsync()).Should().Be(inboxBefore, "the duplicate is recognised by the inbox and recorded nowhere");
        Factory.Bus.Published.OfType<StockReservedIntegrationEvent>().Should().ContainSingle("a no-op handler publishes nothing");
        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        Factory.Bus.DeadLetters.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_OrderSubmitted_with_a_NEW_message_id_for_the_same_order_still_reserves_once()
    {
        var (_, submitted, _) = await ConfirmedOrderAsync();

        // Not the same message: a different producer-side retry. The inbox cannot recognise it, the business key (one
        // reservation per order) does.
        await Factory.Bus.PublishAsync(submitted with { EventId = Guid.NewGuid() }, CancellationToken.None);
        await Factory.DrainAsync();

        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(2);
        Factory.Bus.Published.OfType<StockReservedIntegrationEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_duplicate_StockReserved_confirms_the_order_once_and_causes_no_error()
    {
        var (orderId, _, reserved) = await ConfirmedOrderAsync();
        var orderingInboxBefore = await OrderingInboxCountAsync();

        await Factory.Bus.PublishAsync(reserved, CancellationToken.None);
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        (await FulfillmentAsync(orderId)).Status.Should().Be(FulfillmentStatus.Completed);
        (await OrderingInboxCountAsync()).Should().Be(orderingInboxBefore);
        Factory.Bus.Published.OfType<OrderCancelledIntegrationEvent>().Should().BeEmpty("a repeat must not trigger a release");
        Factory.Bus.DeadLetters.Should().BeEmpty();
    }

    [Fact]
    public async Task A_StockReserved_with_a_new_message_id_for_a_completed_order_is_ignored_by_the_saga_state()
    {
        var (orderId, _, reserved) = await ConfirmedOrderAsync();

        await Factory.Bus.PublishAsync(reserved with { EventId = Guid.NewGuid() }, CancellationToken.None);
        await Factory.DrainAsync();

        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        Factory.Bus.Published.OfType<OrderCancelledIntegrationEvent>().Should().BeEmpty("the state machine, not the inbox, made this a no-op");
    }

    [Fact]
    public async Task A_crash_after_reserving_but_before_the_commit_persists_nothing_and_the_redelivery_succeeds()
    {
        await StockAsync(Tshirt, 5);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));
        Factory.Faults.CrashBeforeCommit = 1;
        await Factory.PublishOrderingOutboxAsync();

        // Delivery attempt 1: Inventory reserves in memory, then dies before the commit.
        (await Factory.Bus.DeliverNextAsync(CancellationToken.None)).Should().BeTrue();

        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0, "the reservation was rolled back with the rest of the unit of work");
        (await ReservationAsync(orderId)).Should().BeNull();
        (await InventoryInboxCountAsync()).Should().Be(0, "the message is NOT recorded as handled, so a redelivery will be processed");
        await using (var scope = Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().OutboxMessages.CountAsync())
                .Should().Be(0, "no announcement for a change that did not happen");
        }

        Factory.Bus.PendingDeliveries.Should().Be(1, "the bus queued the message again");

        await Factory.DrainAsync(); // attempt 2 and the rest of the conversation

        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(2, "reserved exactly once despite two attempts");
        Factory.Bus.DeadLetters.Should().BeEmpty();
    }

    [Fact]
    public async Task A_message_that_keeps_crashing_ends_in_the_dead_letter_list_and_changes_nothing()
    {
        await StockAsync(Tshirt, 5);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));
        Factory.Faults.CrashBeforeCommit = 100;

        await Factory.DrainAsync();

        Factory.Bus.DeadLetters.Should().ContainSingle().Which.Consumer.Should().Be("inventory");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(0);
        (await OrderAsync(orderId)).Status.Should().Be("Submitted", "Ordering is still waiting; the timeout rule is what eventually cancels it");
    }

    [Fact]
    public async Task Two_consumers_racing_on_the_same_message_are_stopped_by_the_inbox_primary_key()
    {
        await StockAsync(Tshirt, 5);
        var orderId = await SubmitOrderAsync((TshirtProduct, 2));
        await Factory.PublishOrderingOutboxAsync();
        var message = Factory.Bus.Published.OfType<OrderSubmittedIntegrationEvent>().Single();

        // While consumer A is between "reserved in memory" and "commit", consumer B handles the SAME message completely.
        Factory.Faults.CompetingWork = async scopes =>
        {
            await using var scope = scopes.CreateAsyncScope();
            await InventoryMessaging.IntegrationEventPipeline.HandleAsync(scope.ServiceProvider, message, CancellationToken.None);
        };

        await Factory.DeliverBusAsync();

        Factory.Bus.DeadLetters.Should().BeEmpty("losing the race is not a failure");
        (await StockLevelAsync(Tshirt)).Reserved.Should().Be(2, "reserved once, not twice");
        (await ReservationAsync(orderId))!.Status.Should().Be(ReservationStatus.Reserved);
        (await InventoryInboxCountAsync()).Should().Be(1, "exactly one inbox row for the message");
        await using var verify = Services.CreateAsyncScope();
        (await verify.ServiceProvider.GetRequiredService<InventoryDbContext>().OutboxMessages.CountAsync())
            .Should().Be(1, "one StockReserved announcement, from the winner only");
    }

    [Fact]
    public async Task The_inbox_row_is_saved_together_with_the_change_it_belongs_to()
    {
        var (orderId, _, _) = await ConfirmedOrderAsync();

        // Ordering handled StockReserved: the order is Confirmed AND the message id is in Ordering's inbox. Never one without the other.
        (await OrderAsync(orderId)).Status.Should().Be("Confirmed");
        (await OrderingInboxCountAsync()).Should().Be(1);
    }
}
