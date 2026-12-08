using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions;
using Ordering.Infrastructure.IntegrationTests.Support;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// The idempotency store (docs/06-presentation/idempotency.md). Two scopes stand in for two simultaneous requests: the second
/// claim of a key runs while the first request is "still in flight".
/// </summary>
public class IdempotencyStoreTests
{
    private static IIdempotencyStore Store(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();

    [Fact]
    public async Task The_first_claim_starts_and_a_concurrent_second_claim_with_the_same_request_is_InProgress()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var first = host.NewScope();
        await using var second = host.NewScope();

        var winner = await Store(first).BeginAsync("k", "hash-1", CancellationToken.None);
        var loser = await Store(second).BeginAsync("k", "hash-1", CancellationToken.None);

        winner.Outcome.Should().Be(IdempotencyOutcome.Started);
        loser.Outcome.Should().Be(IdempotencyOutcome.InProgress, "the unique key admits exactly one claim");
    }

    [Fact]
    public async Task After_completion_the_same_request_replays_the_stored_response()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var first = host.NewScope();
        await Store(first).BeginAsync("k", "hash-1", CancellationToken.None);
        await Store(first).CompleteAsync("k", new StoredResponse(201, "application/json", "{\"orderId\":1}", "/orders/1"), CancellationToken.None);

        await using var retry = host.NewScope();
        var replay = await Store(retry).BeginAsync("k", "hash-1", CancellationToken.None);

        replay.Outcome.Should().Be(IdempotencyOutcome.Replay);
        replay.Stored.Should().Be(new StoredResponse(201, "application/json", "{\"orderId\":1}", "/orders/1"));
    }

    [Fact]
    public async Task The_same_key_with_a_different_request_hash_is_KeyReuse_whether_or_not_the_first_finished()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var first = host.NewScope();
        await Store(first).BeginAsync("k", "hash-1", CancellationToken.None);

        await using var second = host.NewScope();
        var whileRunning = await Store(second).BeginAsync("k", "other-hash", CancellationToken.None);
        await Store(first).CompleteAsync("k", new StoredResponse(200, null, null), CancellationToken.None);
        await using var third = host.NewScope();
        var afterwards = await Store(third).BeginAsync("k", "other-hash", CancellationToken.None);

        whileRunning.Outcome.Should().Be(IdempotencyOutcome.KeyReuse);
        afterwards.Outcome.Should().Be(IdempotencyOutcome.KeyReuse);
    }

    [Fact]
    public async Task A_released_claim_can_be_claimed_again()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var first = host.NewScope();
        await Store(first).BeginAsync("k", "hash-1", CancellationToken.None);
        await Store(first).ReleaseAsync("k", CancellationToken.None);

        await using var retry = host.NewScope();
        var again = await Store(retry).BeginAsync("k", "hash-1", CancellationToken.None);

        again.Outcome.Should().Be(IdempotencyOutcome.Started);
    }

    [Fact]
    public async Task A_claim_that_never_completed_is_taken_over_after_the_timeout()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        await using var crashed = host.NewScope();
        await Store(crashed).BeginAsync("k", "hash-1", CancellationToken.None);

        host.Clock.Advance(TimeSpan.FromSeconds(30));
        await using var tooSoon = host.NewScope();
        var early = await Store(tooSoon).BeginAsync("k", "hash-1", CancellationToken.None);

        host.Clock.Advance(TimeSpan.FromMinutes(5));
        await using var later = host.NewScope();
        var takeover = await Store(later).BeginAsync("k", "hash-1", CancellationToken.None);

        early.Outcome.Should().Be(IdempotencyOutcome.InProgress);
        takeover.Outcome.Should().Be(IdempotencyOutcome.Started, "the first request is presumed dead");
    }
}
