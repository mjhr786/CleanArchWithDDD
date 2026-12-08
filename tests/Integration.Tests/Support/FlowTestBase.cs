using Inventory.Application.Stock.Commands;
using Inventory.Application.Stock.Dtos;
using Inventory.Application.Stock.Queries;
using Inventory.Domain.Reservations;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Fulfillment;
using Ordering.Application.Orders.Commands;
using Ordering.Application.Orders.Dtos;
using Ordering.Application.Orders.Queries;
using Ordering.Domain.Orders;
using Ordering.Infrastructure.Persistence;
using InventoryMessaging = Inventory.Application.Messaging;
using OrderingMessaging = Ordering.Application.Messaging;

namespace Integration.Tests.Support;

/// <summary>Shared helpers: build orders through the real Ordering pipeline, set up stock, and look at both databases.</summary>
public abstract class FlowTestBase : IDisposable
{
    // The demo catalog (Ordering's anti-corruption layer fake) knows these products.
    protected static readonly Guid TshirtProduct = Guid.Parse("11111111-1111-1111-1111-111111111111");
    protected static readonly Guid MugProduct = Guid.Parse("22222222-2222-2222-2222-222222222222");
    protected const string Tshirt = "TSHIRT-BLUE-M";
    protected const string Mug = "MUG-WHITE";

    protected FlowTestBase()
    {
        Factory = new FlowFactory();
    }

    protected FlowFactory Factory { get; }

    protected IServiceProvider Services => Factory.Services;

    public void Dispose()
    {
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }

    // ---- arrange -------------------------------------------------------------------------------------------------

    protected async Task StockAsync(string sku, int onHand)
    {
        await using var scope = Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<InventoryMessaging.ICommandDispatcher>()
            .SendAsync(new ReplenishStockCommand(sku, onHand), CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
    }

    /// <summary>Creates a draft with these lines and an address, then submits it. Returns the order id. Nothing is delivered yet.</summary>
    protected async Task<Guid> SubmitOrderAsync(params (Guid ProductId, int Quantity)[] lines)
    {
        var orderId = await DraftOrderAsync(lines);
        await SendOrderingAsync(new SubmitOrderCommand(orderId));
        return orderId;
    }

    protected async Task<Guid> DraftOrderAsync(params (Guid ProductId, int Quantity)[] lines)
    {
        await using var scope = Services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<OrderingMessaging.ICommandDispatcher>();

        var orderId = (await dispatcher.SendAsync(new CreateDraftOrderCommand(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001")), CancellationToken.None)).Value;
        foreach (var (productId, quantity) in lines)
        {
            (await dispatcher.SendAsync(new AddOrderLineCommand(orderId, productId, quantity), CancellationToken.None)).IsSuccess.Should().BeTrue();
        }

        (await dispatcher.SendAsync(new SetOrderShippingAddressCommand(orderId, "Ada Lovelace", "1 Analytical St", null, "London", "N1 9GU", "GB"), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        return orderId;
    }

    protected async Task SendOrderingAsync<T>(OrderingMessaging.ICommand<T> command)
    {
        await using var scope = Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<OrderingMessaging.ICommandDispatcher>().SendAsync(command, CancellationToken.None);
        result.IsSuccess.Should().BeTrue($"{command.GetType().Name} should succeed but: {(result.IsFailure ? result.Error.ToString() : string.Empty)}");
    }

    protected Task CancelOrderAsync(Guid orderId, string reason) => SendOrderingAsync(new CancelOrderCommand(orderId, reason));

    // ---- assert: look at what is really stored ------------------------------------------------------------------------

    protected async Task<OrderDto> OrderAsync(Guid orderId)
    {
        await using var scope = Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<OrderingMessaging.IQueryDispatcher>()
            .QueryAsync(new GetOrderByIdQuery(orderId), CancellationToken.None);
        return result.Value;
    }

    protected async Task<StockLevelDto> StockLevelAsync(string sku)
    {
        await using var scope = Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<InventoryMessaging.IQueryDispatcher>()
            .QueryAsync(new GetStockLevelQuery(sku), CancellationToken.None);
        return result.Value;
    }

    protected async Task<OrderFulfillmentState> FulfillmentAsync(Guid orderId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().FulfillmentStates.AsNoTracking()
            .SingleAsync(state => state.Id == new OrderId(orderId));
    }

    protected async Task<StockReservation?> ReservationAsync(Guid orderId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().StockReservations.AsNoTracking()
            .FirstOrDefaultAsync(reservation => reservation.Id == new ReservationId(orderId));
    }

    protected async Task<int> InventoryInboxCountAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().InboxMessages.CountAsync();
    }

    protected async Task<int> OrderingInboxCountAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OrderingDbContext>().InboxMessages.CountAsync();
    }
}
