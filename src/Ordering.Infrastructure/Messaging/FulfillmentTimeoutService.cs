using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ordering.Application.Fulfillment;
using Ordering.Application.Messaging;

namespace Ordering.Infrastructure.Messaging;

/// <summary>
/// The background job behind the saga's timeout rule: every <see cref="FulfillmentTimeoutOptions.CheckInterval"/> it asks the
/// Application to cancel orders whose reservation answer is overdue. The job contains no rule: the decision ("overdue means
/// older than ReservationTimeout, measured by IClock") is in <see cref="OrderFulfillmentProcess"/>. Tests call
/// <see cref="RunOnceAsync"/> after moving the fake clock; nothing waits.
/// </summary>
public sealed class FulfillmentTimeoutService(
    IServiceScopeFactory scopeFactory,
    FulfillmentTimeoutOptions options,
    ILogger<FulfillmentTimeoutService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
                await Task.Delay(options.CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Fulfilment timeout check failed; will retry after the check interval");
                try
                {
                    await Task.Delay(options.CheckInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>One check. Returns how many orders were timed out.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();
        var result = await dispatcher.SendAsync(new TimeOutOverdueFulfillmentsCommand(), cancellationToken);

        if (result.IsFailure)
        {
            throw new InvalidOperationException($"The timeout check was rejected: {result.Error}");
        }

        return result.Value;
    }
}

/// <summary>Settings of <see cref="FulfillmentTimeoutService"/> ("Fulfillment:CheckInterval", "Fulfillment:RunTimeoutJob").</summary>
public sealed class FulfillmentTimeoutOptions
{
    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>False = the job is not started (tests call <c>RunOnceAsync</c> themselves).</summary>
    public bool RunJob { get; init; } = true;
}
