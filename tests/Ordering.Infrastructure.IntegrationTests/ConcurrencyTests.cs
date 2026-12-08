using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions;
using Ordering.Application.Errors;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.IntegrationTests.Support;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// Optimistic concurrency with the manual Version token (docs/05-infrastructure/optimistic-concurrency.md). Two scopes stand
/// in for two simultaneous HTTP requests, each with its own DbContext.
/// </summary>
public class ConcurrencyTests
{
    private static async Task<Order> LoadAsync(IServiceScope scope, OrderId id) =>
        (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(id, CancellationToken.None))!;

    private static Task<Ordering.Domain.Results.Result> CommitAsync(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None);

    [Fact]
    public async Task The_second_of_two_conflicting_saves_fails_with_ConcurrencyConflict_and_no_EF_exception_escapes()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var first = host.NewScope();
        await using var second = host.NewScope();
        var orderInFirst = await LoadAsync(first, order.Id);
        var orderInSecond = await LoadAsync(second, order.Id);

        orderInFirst.Cancel("first writer", host.Clock.UtcNow).IsSuccess.Should().BeTrue();
        orderInSecond.Submit(Samples.Limits, host.Clock.UtcNow).IsSuccess.Should().BeTrue();

        (await CommitAsync(first)).IsSuccess.Should().BeTrue();
        var conflict = await CommitAsync(second);

        conflict.IsFailure.Should().BeTrue();
        conflict.Error.Should().Be(ApplicationErrors.ConcurrencyConflict);

        // The first writer's change survived, the second writer's did not.
        await using var verify = host.NewScope();
        (await LoadAsync(verify, order.Id)).Status.Should().Be(OrderStatus.Cancelled);
    }

    [Fact]
    public async Task A_change_to_a_LINE_conflicts_with_a_change_to_the_order_because_the_aggregate_is_the_boundary()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var first = host.NewScope();
        await using var second = host.NewScope();
        var orderInFirst = await LoadAsync(first, order.Id);
        var orderInSecond = await LoadAsync(second, order.Id);

        // The first writer only touches a LINE row; the second changes the ORDER row. Both rely on the same order total.
        orderInFirst.ChangeLineQuantity(orderInFirst.Lines.First().Id, Samples.Qty(9), Samples.Limits, host.Clock.UtcNow).IsSuccess.Should().BeTrue();
        orderInSecond.Cancel("late", host.Clock.UtcNow).IsSuccess.Should().BeTrue();

        (await CommitAsync(first)).IsSuccess.Should().BeTrue();
        (await CommitAsync(second)).Error.Should().Be(ApplicationErrors.ConcurrencyConflict);
    }

    [Fact]
    public async Task Sequential_saves_do_not_conflict_because_each_one_loads_the_latest_version()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        for (var i = 0; i < 3; i++)
        {
            await using var scope = host.NewScope();
            var loaded = await LoadAsync(scope, order.Id);
            loaded.ChangeLineQuantity(loaded.Lines.First().Id, Samples.Qty(i + 2), Samples.Limits, host.Clock.UtcNow).IsSuccess.Should().BeTrue();
            (await CommitAsync(scope)).IsSuccess.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Through_the_command_pipeline_the_loser_sees_a_failed_Result_not_an_exception()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);
        await host.SaveAsync(order);

        await using var racer = host.NewScope();
        var racerOrder = await LoadAsync(racer, order.Id);
        racerOrder.Cancel("racer", host.Clock.UtcNow).IsSuccess.Should().BeTrue();

        // The winning request goes through the real pipeline and commits first...
        await using (var winner = host.NewScope())
        {
            var dispatcher = winner.ServiceProvider.GetRequiredService<Ordering.Application.Messaging.ICommandDispatcher>();
            var won = await dispatcher.SendAsync(new Ordering.Application.Orders.Commands.CancelOrderCommand(order.Id.Value, "winner"), CancellationToken.None);
            won.IsSuccess.Should().BeTrue();
        }

        // ...so the racer's commit, based on stale data, loses.
        (await CommitAsync(racer)).Error.Code.Should().Be("ConcurrencyConflict");
    }
}
