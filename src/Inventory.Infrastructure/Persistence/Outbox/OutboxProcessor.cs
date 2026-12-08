using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Inventory.Application.Abstractions;
using Shared.Messaging;

namespace Inventory.Infrastructure.Persistence.Outbox;

/// <summary>
/// Delivers outbox rows to the <see cref="Shared.Messaging.IIntegrationEventBus"/>, oldest first, and marks them processed.
/// <list type="bullet">
/// <item><b>At least once.</b> Delivery happens first, "processed" is saved second. A crash between the two redelivers the
/// message; consumers deduplicate by EventId.</item>
/// <item><b>Single instance.</b> One poller, one process. Two instances would read the same rows and deliver twice (harmless
/// thanks to idempotent consumers, but wasteful). Running several needs row claiming
/// (docs/05-infrastructure/outbox-pattern.md, "Several instances in production").</item>
/// <item><b>Poison messages.</b> A message that fails <see cref="OutboxProcessorOptions.MaxRetries"/> times keeps its error and
/// is skipped, so one bad message cannot block everything behind it.</item>
/// <item><b>No provider features.</b> Plain "select the oldest unprocessed" query; works on any database.</item>
/// </list>
/// The work of one poll is in <see cref="ProcessOnceAsync"/> so tests call it directly, with no timers.
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    OutboxProcessorOptions options,
    OutboxTypeRegistry registry,
    IClock clock,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                processed = await ProcessOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // The poller must outlive a database hiccup (or a table that does not exist yet).
                logger.LogError(exception, "Outbox poll failed; will retry after the polling interval");
            }

            // More work waiting? Go again immediately. Otherwise sleep.
            if (processed < options.BatchSize)
            {
                try
                {
                    await Task.Delay(options.PollingInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>One poll: delivers up to BatchSize pending messages. Returns how many were delivered successfully.</summary>
    public async Task<int> ProcessOnceAsync(CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var bus = scope.ServiceProvider.GetRequiredService<IIntegrationEventBus>();

            var pending = await dbContext.OutboxMessages
                .Where(message => message.ProcessedOn == null && message.RetryCount < options.MaxRetries)
                .OrderBy(message => message.OccurredOn)
                .ThenBy(message => message.Id)
                .Take(options.BatchSize)
                .ToListAsync(cancellationToken);

            var delivered = 0;
            foreach (var message in pending)
            {
                try
                {
                    await bus.PublishAsync(registry.ToEvent(message), cancellationToken);
                    message.ProcessedOn = clock.UtcNow;
                    message.Error = null;
                    delivered++;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    message.RetryCount++;
                    message.Error = Truncate(exception.Message);
                    logger.LogWarning(
                        exception,
                        "Outbox message {MessageId} ({Type}) failed delivery {Attempt}/{Max}{Poison}",
                        message.Id,
                        message.Type,
                        message.RetryCount,
                        options.MaxRetries,
                        message.RetryCount >= options.MaxRetries ? " and is now a poison message" : string.Empty);
                }

                // Saved per message: the window in which a crash causes a redelivery is as small as it can be.
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return delivered;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private static string Truncate(string text) => text.Length <= 2000 ? text : text[..2000];
}
