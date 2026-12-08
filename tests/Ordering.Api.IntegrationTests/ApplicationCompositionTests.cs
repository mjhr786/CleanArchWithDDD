using Microsoft.Extensions.DependencyInjection;
using Ordering.Api.Composition;
using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Shared.Contracts;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Commands;
using Ordering.Application.Orders.Dtos;
using Ordering.Application.Orders.Queries;
using Ordering.Application.Validation;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Orders.Events;
using Ordering.Domain.Results;

namespace Ordering.Api.IntegrationTests;

/// <summary>
/// Proves the composition root wires the Application layer completely, using the REAL container (not the hand-made fake of the unit
/// tests). The ports that Infrastructure will implement later are replaced by stubs that must never be reached.
/// </summary>
public class ApplicationCompositionTests
{
    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();

        services.AddScoped<IOrderRepository, UnreachablePorts>();
        services.AddScoped<IOrderReadRepository, UnreachablePorts>();
        services.AddScoped<IUnitOfWork, UnreachablePorts>();
        services.AddScoped<ICatalogPriceProvider, UnreachablePorts>();
        services.AddScoped<IIntegrationEventPublisher, UnreachablePorts>();
        services.AddScoped<IOrderLimitsProvider, UnreachablePorts>();
        services.AddScoped<IClock, UnreachablePorts>();
        services.AddScoped<IOrderFulfillmentStates, UnreachablePorts>();
        services.AddSingleton(new FulfillmentOptions());

        // ValidateOnBuild fails the test if any registered service has a dependency nobody registered.
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    [Fact]
    public void The_container_can_build_every_registered_service()
    {
        using var provider = BuildProvider();

        provider.Should().NotBeNull();
    }

    [Fact]
    public void Every_command_has_exactly_one_handler_and_a_validator()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var commands = typeof(ICommandHandler<,>).Assembly.GetTypes()
            .Where(type => type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>))
                && type.Namespace == "Ordering.Application.Orders.Commands")
            .ToList();

        commands.Should().HaveCount(9);
        foreach (var command in commands)
        {
            var resultType = command.GetInterfaces().Single(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>)).GetGenericArguments()[0];
            var handlers = (System.Collections.IEnumerable)scope.ServiceProvider.GetRequiredService(
                typeof(IEnumerable<>).MakeGenericType(typeof(ICommandHandler<,>).MakeGenericType(command, resultType)));
            handlers.Cast<object>().Should().ContainSingle($"{command.Name} needs exactly one handler");

            var validators = (System.Collections.IEnumerable)scope.ServiceProvider.GetRequiredService(
                typeof(IEnumerable<>).MakeGenericType(typeof(IValidator<>).MakeGenericType(command)));
            validators.Cast<object>().Should().ContainSingle($"{command.Name} needs a validator");
        }
    }

    [Fact]
    public void The_saga_commands_and_integration_handlers_have_exactly_one_handler_each()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetServices<ICommandHandler<ApplyStockReservedCommand, Unit>>().Should().ContainSingle();
        services.GetServices<ICommandHandler<ApplyStockReservationFailedCommand, Unit>>().Should().ContainSingle();
        services.GetServices<ICommandHandler<TimeOutOverdueFulfillmentsCommand, int>>().Should().ContainSingle();
        services.GetServices<Shared.Messaging.IIntegrationEventHandler<Shared.Contracts.Inventory.StockReservedIntegrationEvent>>().Should().ContainSingle();
        services.GetServices<Shared.Messaging.IIntegrationEventHandler<Shared.Contracts.Inventory.StockReservationFailedIntegrationEvent>>().Should().ContainSingle();
    }

    [Fact]
    public void Every_query_has_exactly_one_handler()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetServices<IQueryHandler<GetOrderByIdQuery, OrderDto>>().Should().ContainSingle();
        scope.ServiceProvider.GetServices<IQueryHandler<ListOrdersForCustomerQuery, PagedResult<OrderSummaryDto>>>().Should().ContainSingle();
    }

    [Fact]
    public void Domain_events_with_a_cross_context_policy_have_a_handler()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetServices<IDomainEventHandler<OrderSubmitted>>().Should().ContainSingle();
        scope.ServiceProvider.GetServices<IDomainEventHandler<OrderCancelled>>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_malformed_command_is_rejected_by_the_real_pipeline_before_any_port_is_touched()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();

        var result = await dispatcher.SendAsync(new CreateDraftOrderCommand(Guid.Empty), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("ValidationFailed");
    }

    [Fact]
    public async Task A_malformed_query_is_rejected_by_the_real_query_pipeline()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IQueryDispatcher>();

        var result = await dispatcher.QueryAsync(new ListOrdersForCustomerQuery(Guid.NewGuid(), Page: 0), CancellationToken.None);

        result.Error.Code.Should().Be("ValidationFailed");
    }

    /// <summary>One stub for every port: any call means the pipeline reached a place it should not have.</summary>
    private sealed class UnreachablePorts :
        IOrderRepository, IOrderReadRepository, IUnitOfWork, ICatalogPriceProvider, IIntegrationEventPublisher, IOrderLimitsProvider, IClock, IOrderFulfillmentStates
    {
        public OrderLimits Current => throw Unreachable();

        public DateTimeOffset UtcNow => throw Unreachable();

        public void Add(Order order) => throw Unreachable();

        public Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken) => throw Unreachable();

        public Task<IReadOnlyList<Order>> ListAsync(Specification<Order> specification, CancellationToken cancellationToken) => throw Unreachable();

        Task<OrderDto?> IOrderReadRepository.GetByIdAsync(Guid orderId, CancellationToken cancellationToken) => throw Unreachable();

        public Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken) => throw Unreachable();

        public Task<Result> CommitAsync(CancellationToken cancellationToken) => throw Unreachable();

        public Task<CatalogProduct?> FindAsync(ProductId productId, CancellationToken cancellationToken) => throw Unreachable();

        public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken) => throw Unreachable();

        public Task<OrderFulfillmentState?> GetAsync(OrderId orderId, CancellationToken cancellationToken) => throw Unreachable();

        public void Add(OrderFulfillmentState state) => throw Unreachable();

        public Task<IReadOnlyList<OrderFulfillmentState>> ListAwaitingStartedAtOrBeforeAsync(DateTimeOffset startedAtOrBefore, int maxCount, CancellationToken cancellationToken) =>
            throw Unreachable();

        private static InvalidOperationException Unreachable() => new("A port was used where the test expected the pipeline to stop earlier.");
    }
}
