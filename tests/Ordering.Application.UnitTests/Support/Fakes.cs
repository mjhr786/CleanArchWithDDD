using Ordering.Application.Abstractions;
using Ordering.Application.Fulfillment;
using Shared.Contracts;
using Ordering.Application.Messaging;
using Ordering.Application.Orders.Dtos;
using Ordering.Domain.Abstractions;
using Ordering.Domain.Orders;
using Ordering.Domain.Results;
using Ordering.Domain.Shared;

namespace Ordering.Application.UnitTests.Support;

// Hand-written fakes of the ports (no mocking library, see CLAUDE.md). Each one is a few lines,
// which is itself a sign the ports are the right size.

/// <summary>A shared list of what happened, in order, so tests can assert "commit came BEFORE publish".</summary>
public sealed class Journal
{
    private readonly List<string> _entries = [];

    public IReadOnlyList<string> Entries => _entries;

    public void Add(string entry) => _entries.Add(entry);
}

public sealed class InMemoryOrderRepository : IOrderRepository
{
    private readonly Dictionary<OrderId, Order> _orders = [];

    public IReadOnlyCollection<Order> All => _orders.Values;

    public void Seed(Order order) => _orders[order.Id] = order;

    public void Add(Order order) => _orders[order.Id] = order;

    public Task<Order?> GetByIdAsync(OrderId id, CancellationToken cancellationToken) =>
        Task.FromResult(_orders.GetValueOrDefault(id));

    public Task<IReadOnlyList<Order>> ListAsync(Specification<Order> specification, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Order>>(_orders.Values.Where(specification.IsSatisfiedBy).ToList());
}

/// <summary>
/// Stands in for the EF adapter: like the real one, a commit first hands the tracked aggregates' events to the
/// dispatcher (inside the "transaction"), and only then makes the change permanent.
/// </summary>
public sealed class FakeUnitOfWork(InMemoryOrderRepository orders, Journal? journal = null) : IUnitOfWork
{
    public int Commits { get; private set; }

    public Exception? ThrowOnCommit { get; set; }

    /// <summary>When set, the commit returns this failure (for example a concurrency conflict) instead of succeeding.</summary>
    public Error? FailCommitWith { get; set; }

    /// <summary>Set after construction because the dispatcher needs the service provider that contains this unit of work.</summary>
    public IDomainEventDispatcher? Dispatcher { get; set; }

    public async Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        var events = orders.All.SelectMany(order => order.DomainEvents).ToList();
        if (Dispatcher is not null)
        {
            await Dispatcher.DispatchAsync(events, cancellationToken);
        }

        foreach (var order in orders.All)
        {
            order.ClearDomainEvents();
        }

        if (ThrowOnCommit is not null)
        {
            throw ThrowOnCommit;
        }

        if (FailCommitWith is not null)
        {
            return Result.Failure(FailCommitWith);
        }

        Commits++;
        journal?.Add("commit");
        return Result.Success();
    }
}

public sealed class FixedClock(DateTimeOffset now) : IClock
{
    public static readonly DateTimeOffset DefaultNow = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public FixedClock()
        : this(DefaultNow)
    {
    }

    public DateTimeOffset UtcNow => now;
}

public sealed class FixedLimits(decimal max) : IOrderLimitsProvider
{
    public FixedLimits()
        : this(10_000m)
    {
    }

    public OrderLimits Current => OrderLimits.Of(max);
}

public sealed class FakeCatalog : ICatalogPriceProvider
{
    private readonly Dictionary<ProductId, CatalogProduct> _products = [];

    public CatalogProduct Add(string sku, decimal price, string name = "Test product", Currency? currency = null)
    {
        var product = new CatalogProduct(
            ProductId.New(),
            Sku.Create(sku).Value,
            name,
            Money.Create(price, currency ?? Currency.Usd).Value);
        _products[product.ProductId] = product;
        return product;
    }

    public Task<CatalogProduct?> FindAsync(ProductId productId, CancellationToken cancellationToken) =>
        Task.FromResult(_products.GetValueOrDefault(productId));
}

public sealed class RecordingPublisher(Journal? journal = null) : IIntegrationEventPublisher
{
    private readonly List<IntegrationEvent> _published = [];

    public List<IntegrationEvent> Published => _published;

    public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        _published.Add(integrationEvent);
        journal?.Add($"publish {integrationEvent.GetType().Name}");
        return Task.CompletedTask;
    }
}

public sealed class RecordingLogger : IApplicationLogger
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines => _lines;

    public void Information(string messageTemplate, params object?[] values) => _lines.Add($"INFO {Render(messageTemplate, values)}");

    public void Warning(string messageTemplate, params object?[] values) => _lines.Add($"WARN {Render(messageTemplate, values)}");

    public void Error(Exception exception, string messageTemplate, params object?[] values) =>
        _lines.Add($"ERROR {Render(messageTemplate, values)} [{exception.GetType().Name}]");

    // Renders "Command {Command} failed" with values by position; good enough to assert on.
    private static string Render(string template, object?[] values)
    {
        var rendered = template;
        foreach (var value in values)
        {
            var start = rendered.IndexOf('{', StringComparison.Ordinal);
            var end = rendered.IndexOf('}', StringComparison.Ordinal);
            if (start < 0 || end < start)
            {
                break;
            }

            rendered = string.Concat(rendered.AsSpan(0, start), value?.ToString(), rendered.AsSpan(end + 1));
        }

        return rendered;
    }
}

public sealed class FakeReadRepository : IOrderReadRepository
{
    private readonly Dictionary<Guid, OrderDto> _orders = [];

    public (Guid CustomerId, int Page, int PageSize)? LastListRequest { get; private set; }

    public PagedResult<OrderSummaryDto> PageToReturn { get; set; } = new([], 1, 20, 0);

    public void Seed(OrderDto order) => _orders[order.Id] = order;

    public Task<OrderDto?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(_orders.GetValueOrDefault(orderId));

    public Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        LastListRequest = (customerId, page, pageSize);
        return Task.FromResult(PageToReturn);
    }
}

/// <summary>A minimal IServiceProvider: enough for the dispatchers to find handlers, validators and event handlers.</summary>
public sealed class FakeServiceProvider : IServiceProvider
{
    private readonly Dictionary<Type, List<object>> _services = [];

    public FakeServiceProvider Add<TService>(TService instance)
        where TService : notnull
    {
        if (!_services.TryGetValue(typeof(TService), out var list))
        {
            _services[typeof(TService)] = list = [];
        }

        list.Add(instance);
        return this;
    }

    public object? GetService(Type serviceType)
    {
        if (_services.TryGetValue(serviceType, out var exact))
        {
            return exact[0];
        }

        // The container answers IEnumerable<T> with every registration of T (or an empty sequence).
        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            var itemType = serviceType.GetGenericArguments()[0];
            var items = _services.GetValueOrDefault(itemType) ?? [];
            var array = Array.CreateInstance(itemType, items.Count);
            for (var i = 0; i < items.Count; i++)
            {
                array.SetValue(items[i], i);
            }

            return array;
        }

        return null;
    }
}

/// <summary>In-memory stand-in for the fulfilment-state table.</summary>
public sealed class InMemoryFulfillmentStates : IOrderFulfillmentStates
{
    private readonly Dictionary<OrderId, OrderFulfillmentState> _states = [];

    public IReadOnlyCollection<OrderFulfillmentState> All => _states.Values;

    public Task<OrderFulfillmentState?> GetAsync(OrderId orderId, CancellationToken cancellationToken) =>
        Task.FromResult(_states.GetValueOrDefault(orderId));

    public void Add(OrderFulfillmentState state) => _states[state.Id] = state;

    public Task<IReadOnlyList<OrderFulfillmentState>> ListAwaitingStartedAtOrBeforeAsync(
        DateTimeOffset startedAtOrBefore,
        int maxCount,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OrderFulfillmentState>>(_states.Values
            .Where(state => state.IsAwaitingReservation && state.StartedOn <= startedAtOrBefore)
            .OrderBy(state => state.StartedOn)
            .Take(maxCount)
            .ToList());
}
