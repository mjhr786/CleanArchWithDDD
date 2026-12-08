using Integration.Tests.Support;
using Inventory.Application.Errors;
using Inventory.Application.Stock.Commands;
using Inventory.Application.Stock.Dtos;
using Inventory.Domain.Reservations;
using Inventory.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using InventoryMessaging = Inventory.Application.Messaging;

namespace Integration.Tests;

/// <summary>
/// Optimistic concurrency + the explicit retry decorator, on Inventory alone. The race is reproduced deterministically: a test-only
/// domain-event handler runs INSIDE the reservation (after the stock was changed in memory, before the write) and lets a competitor
/// finish first. No threads, no timing luck.
/// </summary>
public class InventoryConcurrencyTests : FlowTestBase
{
    private static readonly Guid FirstOrder = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid SecondOrder = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private async Task<Result<ReservationOutcomeDto>> ReserveAsync(Guid orderId, int quantity = 1)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InventoryMessaging.ICommandDispatcher>()
            .SendAsync(new ReserveStockForOrderCommand(orderId, [new ReserveLine(Mug, quantity)]), CancellationToken.None);
    }

    [Fact]
    public async Task Two_concurrent_reservations_for_the_last_unit_result_in_exactly_one_success()
    {
        await StockAsync(Mug, 1);
        var competitorRuns = 0;

        // While the FIRST order is about to commit, the SECOND order reserves the last unit and commits.
        Factory.Faults.CompetingWork = async _ =>
        {
            competitorRuns++;
            (await ReserveAsync(SecondOrder)).Value.Status.Should().Be("Reserved");
        };

        var first = await ReserveAsync(FirstOrder);

        competitorRuns.Should().Be(1);
        first.IsSuccess.Should().BeTrue("a lost race ends in a normal business answer after the retry, not in an error");
        first.Value.Status.Should().Be("Failed", "after the conflict the retry saw the stock the winner left behind");
        first.Value.FailureReason.Should().Be("InsufficientStock");

        (await ReservationAsync(SecondOrder))!.Status.Should().Be(ReservationStatus.Reserved);
        (await ReservationAsync(FirstOrder))!.Status.Should().Be(ReservationStatus.Failed);
        (await StockLevelAsync(Mug)).Should().BeEquivalentTo(new StockLevelDto(Mug, 1, 1, 0), "exactly one unit reserved, never two");
    }

    [Fact]
    public async Task When_the_stock_stays_contended_for_every_attempt_the_command_fails_with_a_clear_error_and_changes_nothing()
    {
        await StockAsync(Mug, 5);
        var attempts = 0;

        // A competing write lands on EVERY attempt (SQL straight on the connection: "someone else keeps changing the row").
        Factory.Faults.CompetingWork = _ =>
        {
            attempts++;
            using var command = Factory.InventoryConnection.CreateCommand();
            command.CommandText = "UPDATE StockItems SET Version = Version + 1";
            command.ExecuteNonQuery();
            return Task.CompletedTask;
        };

        var result = await ReserveAsync(FirstOrder);

        attempts.Should().Be(3, "Inventory:ConcurrencyRetry:MaxAttempts is 3 in these tests");
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ApplicationErrors.ConcurrencyRetriesExhausted);
        (await ReservationAsync(FirstOrder)).Should().BeNull();
        (await StockLevelAsync(Mug)).Reserved.Should().Be(0);
    }

    [Fact]
    public async Task A_business_failure_is_never_retried()
    {
        await StockAsync(Mug, 1);
        var competitorRuns = 0;
        Factory.Faults.CompetingWork = _ =>
        {
            competitorRuns++;
            return Task.CompletedTask;
        };

        // Wants 2, has 1: a plain business failure. The handler runs once; the hook (StockReserved only) never fires.
        var result = await ReserveAsync(FirstOrder, quantity: 2);

        result.Value.FailureReason.Should().Be("InsufficientStock");
        competitorRuns.Should().Be(0);
    }

    [Fact]
    public async Task Replenishing_and_reading_the_stock_level_go_through_the_same_pipeline()
    {
        await StockAsync(Mug, 3);
        await StockAsync(Mug, 4);

        (await StockLevelAsync(Mug)).Should().BeEquivalentTo(new StockLevelDto(Mug, 7, 0, 7));
    }
}
