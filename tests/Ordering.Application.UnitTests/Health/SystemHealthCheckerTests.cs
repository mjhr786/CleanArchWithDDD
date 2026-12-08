using Ordering.Application.Abstractions;
using Ordering.Application.Health;

namespace Ordering.Application.UnitTests.Health;

public class SystemHealthCheckerTests
{
    // A hand-written fake: the port is tiny, so no mocking library is needed (and none is allowed, see CLAUDE.md).
    private sealed class FakeDatabaseProbe(Func<Task<bool>> behaviour) : IDatabaseProbe
    {
        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => behaviour();
    }

    [Fact]
    public async Task Healthy_when_the_database_is_available()
    {
        var checker = new SystemHealthChecker(new FakeDatabaseProbe(() => Task.FromResult(true)));

        var report = await checker.CheckAsync(CancellationToken.None);

        report.Should().Be(new HealthReport(HealthStatus.Healthy, DatabaseAvailable: true));
    }

    [Fact]
    public async Task Unhealthy_when_the_database_is_not_available()
    {
        var checker = new SystemHealthChecker(new FakeDatabaseProbe(() => Task.FromResult(false)));

        var report = await checker.CheckAsync(CancellationToken.None);

        report.Should().Be(new HealthReport(HealthStatus.Unhealthy, DatabaseAvailable: false));
    }

    [Fact]
    public async Task Unhealthy_when_the_probe_throws()
    {
        var checker = new SystemHealthChecker(
            new FakeDatabaseProbe(() => throw new InvalidOperationException("db down")));

        var report = await checker.CheckAsync(CancellationToken.None);

        report.Status.Should().Be(HealthStatus.Unhealthy);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var checker = new SystemHealthChecker(
            new FakeDatabaseProbe(() => throw new OperationCanceledException(cancellation.Token)));

        var act = () => checker.CheckAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
