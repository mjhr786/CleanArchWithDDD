using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.IntegrationEvents;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Infrastructure.IntegrationTests.Support;
using Ordering.Infrastructure.Persistence;
using Ordering.Infrastructure.Persistence.Outbox;

namespace Ordering.Infrastructure.IntegrationTests;

/// <summary>
/// The transactional outbox (docs/05-infrastructure/outbox-pattern.md): the aggregate change and the integration event are
/// written by ONE SaveChanges, so they exist together or not at all; a separate poller delivers them at least once.
/// </summary>
public class OutboxTests
{
    private static readonly Guid TshirtProduct = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>Runs create, add line, set address through the REAL pipeline and returns the draft's id.</summary>
    private static async Task<Guid> ReadyDraftAsync(OrderingTestHost host)
    {
        await using var scope = host.NewScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();
        var orderId = (await dispatcher.SendAsync(new CreateDraftOrderCommand(Guid.NewGuid()), CancellationToken.None)).Value;
        (await dispatcher.SendAsync(new AddOrderLineCommand(orderId, TshirtProduct, 2), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await dispatcher.SendAsync(new SetOrderShippingAddressCommand(orderId, "Ada", "1 St", null, "London", "N1", "GB"), CancellationToken.None)).IsSuccess.Should().BeTrue();
        return orderId;
    }

    private static async Task<Guid> SubmitAsync(OrderingTestHost host, Guid orderId)
    {
        await using var scope = host.NewScope();
        var result = await scope.ServiceProvider.GetRequiredService<ICommandDispatcher>().SendAsync(new SubmitOrderCommand(orderId), CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return orderId;
    }

    private static async Task<List<OutboxMessage>> OutboxRowsAsync(OrderingTestHost host)
    {
        await using var scope = host.NewScope();
        return await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().OutboxMessages.AsNoTracking().ToListAsync();
    }

    private static async Task<OrderStatus> StatusAsync(OrderingTestHost host, Guid orderId)
    {
        await using var scope = host.NewScope();
        return (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(new OrderId(orderId), CancellationToken.None))!.Status;
    }

    // ---- atomicity ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task When_the_aggregate_save_succeeds_the_outbox_message_exists_with_the_event_payload()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var orderId = await ReadyDraftAsync(host);

        await SubmitAsync(host, orderId);

        (await StatusAsync(host, orderId)).Should().Be(OrderStatus.Submitted);
        var message = (await OutboxRowsAsync(host)).Should().ContainSingle().Subject;
        message.Type.Should().Be("OrderSubmitted.v1");
        message.ProcessedOn.Should().BeNull("nothing has delivered it yet");
        message.RetryCount.Should().Be(0);
        message.Payload.Should().Contain(orderId.ToString());
    }

    [Fact]
    public async Task When_a_domain_event_handler_throws_neither_the_aggregate_change_nor_an_outbox_message_is_persisted()
    {
        await using var host = await OrderingTestHost.CreateAsync(services =>
            services.AddScoped<IDomainEventHandler<OrderSubmitted>, ExplodingHandler>());
        var orderId = await ReadyDraftAsync(host);

        await using (var scope = host.NewScope())
        {
            var act = () => scope.ServiceProvider.GetRequiredService<ICommandDispatcher>().SendAsync(new SubmitOrderCommand(orderId), CancellationToken.None);
            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("handler exploded");
        }

        (await StatusAsync(host, orderId)).Should().Be(OrderStatus.Draft, "the submit must have been rolled back");
        (await OutboxRowsAsync(host)).Should().BeEmpty("the outbox row must roll back together with the order");
    }

    [Fact]
    public async Task When_the_database_rejects_the_save_mid_way_the_order_insert_is_rolled_back_too()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var order = Samples.DraftWithTwoLines(host.Clock.UtcNow);

        await using (var scope = host.NewScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            dbContext.Orders.Add(order);

            // A row that violates the table's NOT NULL constraint on Type. EF writes the order first and then fails on this row.
            dbContext.OutboxMessages.Add(new OutboxMessage { Id = Guid.NewGuid(), OccurredOn = host.Clock.UtcNow, Type = null!, Payload = "{}" });

            var act = () => dbContext.SaveChangesAsync();
            await act.Should().ThrowAsync<DbUpdateException>();
        }

        await using var verify = host.NewScope();
        (await verify.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(order.Id, CancellationToken.None))
            .Should().BeNull("the order INSERT shared a transaction with the failing row");
        (await OutboxRowsAsync(host)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_command_that_raises_no_integration_event_writes_no_outbox_row()
    {
        await using var host = await OrderingTestHost.CreateAsync();

        _ = await ReadyDraftAsync(host);

        (await OutboxRowsAsync(host)).Should().BeEmpty("only OrderSubmitted and OrderCancelled are published to other contexts");
    }

    // ---- delivery -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_processor_delivers_a_message_once_and_marks_it_processed()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var seen = new List<IIntegrationEvent>();
        host.Bus.Subscribe("inventory", (e, _) =>
        {
            seen.Add(e);
            return Task.CompletedTask;
        });
        await SubmitAsync(host, await ReadyDraftAsync(host));
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        (await host.Processor.ProcessOnceAsync(CancellationToken.None)).Should().Be(1);

        seen.Should().ContainSingle().Which.Should().BeOfType<OrderSubmittedIntegrationEvent>();
        var row = (await OutboxRowsAsync(host)).Single();
        row.ProcessedOn.Should().Be(host.Clock.UtcNow);
        row.Error.Should().BeNull();
    }

    [Fact]
    public async Task Running_the_processor_twice_over_the_same_message_has_the_effect_once()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var effects = 0;
        host.Bus.Subscribe("inventory", (_, _) =>
        {
            effects++;
            return Task.CompletedTask;
        });
        await SubmitAsync(host, await ReadyDraftAsync(host));

        await host.Processor.ProcessOnceAsync(CancellationToken.None);
        var secondRun = await host.Processor.ProcessOnceAsync(CancellationToken.None);

        secondRun.Should().Be(0, "a processed message is not picked up again");
        effects.Should().Be(1);
        host.Bus.Delivered.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_message_delivered_twice_because_of_a_crash_before_it_was_marked_processed_is_deduplicated_by_the_consumer()
    {
        await using var host = await OrderingTestHost.CreateAsync();
        var effects = 0;
        host.Bus.Subscribe("inventory", (_, _) =>
        {
            effects++;
            return Task.CompletedTask;
        });
        await SubmitAsync(host, await ReadyDraftAsync(host));
        await host.Processor.ProcessOnceAsync(CancellationToken.None);

        // Simulate the crash: the broker got the message but the "processed" mark was lost.
        await using (var scope = host.NewScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().OutboxMessages
                .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.ProcessedOn, (DateTimeOffset?)null));
        }

        await host.Processor.ProcessOnceAsync(CancellationToken.None);

        host.Bus.Delivered.Should().HaveCount(2, "at-least-once delivery really did deliver twice");
        effects.Should().Be(1, "the idempotent consumer ignored the repeat EventId");
    }

    [Fact]
    public async Task A_message_that_keeps_failing_becomes_a_poison_message_that_is_skipped_and_does_not_block_the_next_one()
    {
        await using var host = await OrderingTestHost.CreateAsync(outbox: new OutboxProcessorOptions { MaxRetries = 2, BatchSize = 10 });
        var healthy = 0;
        host.Bus.Subscribe("flaky", (e, _) =>
            e is OrderSubmittedIntegrationEvent submitted && submitted.TotalAmount > 1000m
                ? throw new InvalidOperationException("consumer rejected it")
                : Task.FromResult(healthy++));

        // First message: poison (a big order the consumer always rejects). Second: fine.
        var bigOrder = await ReadyDraftAsync(host);
        await using (var scope = host.NewScope())
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();
            var line = (await scope.ServiceProvider.GetRequiredService<IOrderRepository>().GetByIdAsync(new OrderId(bigOrder), CancellationToken.None))!.Lines.Single().Id;
            (await dispatcher.SendAsync(new ChangeOrderLineQuantityCommand(bigOrder, line.Value, 100), CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        await SubmitAsync(host, bigOrder);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await SubmitAsync(host, await ReadyDraftAsync(host));

        await host.Processor.ProcessOnceAsync(CancellationToken.None); // poison fails (1), healthy delivered
        await host.Processor.ProcessOnceAsync(CancellationToken.None); // poison fails (2) -> poison
        var third = await host.Processor.ProcessOnceAsync(CancellationToken.None);

        third.Should().Be(0, "the poison message is skipped; nothing else is waiting");
        healthy.Should().Be(1, "the healthy message behind the poison one was delivered");
        var rows = await OutboxRowsAsync(host);
        var poison = rows.Single(row => row.ProcessedOn is null);
        poison.RetryCount.Should().Be(2);
        poison.Error.Should().Be("consumer rejected it");
        rows.Count(row => row.ProcessedOn is not null).Should().Be(1);
    }

    [Fact]
    public void Every_integration_event_in_the_application_is_registered_in_the_type_registry()
    {
        var registry = OutboxTypeRegistry.CreateDefault();
        var integrationEvents = typeof(IIntegrationEvent).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IIntegrationEvent).IsAssignableFrom(type));

        foreach (var type in integrationEvents)
        {
            var sample = (IIntegrationEvent)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            var act = () => registry.ToMessage(sample);
            act.Should().NotThrow($"{type.Name} must be registered, or publishing it fails at run time");
        }

    }

    private sealed class ExplodingHandler : IDomainEventHandler<OrderSubmitted>
    {
        public Task HandleAsync(OrderSubmitted domainEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("handler exploded");
    }
}
