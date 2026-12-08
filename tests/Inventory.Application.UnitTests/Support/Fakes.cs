using Inventory.Application.Abstractions;
using Inventory.Application.Stock.Dtos;
using Inventory.Domain.Reservations;
using Inventory.Domain.Results;
using Inventory.Domain.Stock;
using Shared.Contracts;

namespace Inventory.Application.UnitTests.Support;

// Hand-written fakes of the ports (no mocking library, see CLAUDE.md).

public sealed class InMemoryStockItems : IStockItemRepository
{
    private readonly Dictionary<Sku, StockItem> _items = [];

    public IReadOnlyCollection<StockItem> All => _items.Values;

    public StockItem Seed(string sku, int onHand)
    {
        var item = StockItem.Create(Sku.Create(sku).Value, onHand).Value;
        _items[item.Id] = item;
        return item;
    }

    public Task<StockItem?> GetByIdAsync(Sku sku, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault(sku));

    public Task<IReadOnlyDictionary<Sku, StockItem>> GetManyAsync(IReadOnlyCollection<Sku> skus, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Sku, StockItem>>(skus.Where(_items.ContainsKey).ToDictionary(sku => sku, sku => _items[sku]));

    public void Add(StockItem item) => _items[item.Id] = item;
}

public sealed class InMemoryReservations : IStockReservationRepository
{
    private readonly Dictionary<ReservationId, StockReservation> _reservations = [];

    public IReadOnlyCollection<StockReservation> All => _reservations.Values;

    public Task<StockReservation?> GetByIdAsync(ReservationId id, CancellationToken cancellationToken) =>
        Task.FromResult(_reservations.GetValueOrDefault(id));

    public void Add(StockReservation reservation) => _reservations[reservation.Id] = reservation;
}

/// <summary>Counts commits and can be told to fail the next N commits with a given error (a concurrency conflict, for example).</summary>
public sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Commits { get; private set; }

    public int Attempts { get; private set; }

    public Queue<Error> FailWith { get; } = new();

    public Task<Result> CommitAsync(CancellationToken cancellationToken)
    {
        Attempts++;
        if (FailWith.TryDequeue(out var error))
        {
            return Task.FromResult(Result.Failure(error));
        }

        Commits++;
        return Task.FromResult(Result.Success());
    }
}

public sealed class FixedClock : IClock
{
    public static readonly DateTimeOffset DefaultNow = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow => DefaultNow;
}

public sealed class RecordingPublisher : IIntegrationEventPublisher
{
    public List<IntegrationEvent> Published { get; } = [];

    public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }
}

public sealed class RecordingLogger : IApplicationLogger
{
    public List<string> Lines { get; } = [];

    public void Information(string messageTemplate, params object?[] values) => Lines.Add($"INFO {messageTemplate}");

    public void Warning(string messageTemplate, params object?[] values) => Lines.Add($"WARN {messageTemplate}");

    public void Error(Exception exception, string messageTemplate, params object?[] values) => Lines.Add($"ERROR {messageTemplate}");
}

public sealed class FakeInbox : IInbox
{
    public HashSet<Guid> Processed { get; } = [];

    public List<(Guid Id, string Type)> Recorded { get; } = [];

    public Task<bool> HasProcessedAsync(Guid messageId, CancellationToken cancellationToken) => Task.FromResult(Processed.Contains(messageId));

    public void Record(Guid messageId, string messageType, DateTimeOffset now) => Recorded.Add((messageId, messageType));
}

public sealed class FakeStockReads : IStockReadRepository
{
    public Dictionary<string, StockLevelDto> Levels { get; } = [];

    public Task<StockLevelDto?> GetStockLevelAsync(string sku, CancellationToken cancellationToken) =>
        Task.FromResult(Levels.GetValueOrDefault(sku));
}

/// <summary>A tiny IServiceProvider: exact registrations, plus IEnumerable&lt;T&gt; over what was added for T.</summary>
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

        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>))
        {
            var element = serviceType.GetGenericArguments()[0];
            var items = _services.GetValueOrDefault(element) ?? [];
            var typed = Array.CreateInstance(element, items.Count);
            for (var i = 0; i < items.Count; i++)
            {
                typed.SetValue(items[i], i);
            }

            return typed;
        }

        return null;
    }
}
