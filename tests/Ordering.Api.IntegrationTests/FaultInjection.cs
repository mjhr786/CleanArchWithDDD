using Ordering.Application.Messaging;
using Ordering.Domain.Orders.Events;

namespace Ordering.Api.IntegrationTests;

/// <summary>Switches for <see cref="FaultInjectingSubmittedHandler"/>. Everything is off unless a test turns it on.</summary>
public sealed class FaultInjection
{
    /// <summary>The handler throws: simulates a bug somewhere inside the command (expected: 500, nothing saved).</summary>
    public bool ThrowOnSubmit { get; set; }

    /// <summary>
    /// The handler changes the order's row through ANOTHER writer between "load" and "save": exactly what a second user
    /// submitting at the same moment would do (expected: 409 ConcurrencyConflict, nothing saved).
    /// </summary>
    public bool CompetingWriteOnSubmit { get; set; }
}

/// <summary>
/// A domain event handler that exists only in tests. It runs inside the command, after the order was loaded and before the
/// save, which is the one moment a race can be reproduced deterministically over HTTP.
/// </summary>
public sealed class FaultInjectingSubmittedHandler(FaultInjection faults, OrderingApiFactory factory) : IDomainEventHandler<OrderSubmitted>
{
    public Task HandleAsync(OrderSubmitted domainEvent, CancellationToken cancellationToken)
    {
        if (faults.ThrowOnSubmit)
        {
            throw new InvalidOperationException("secret-internal-detail: connection string, stack, etc.");
        }

        if (faults.CompetingWriteOnSubmit)
        {
            using var command = factory.Connection.CreateCommand();
            command.CommandText = "UPDATE Orders SET Version = Version + 1";
            command.ExecuteNonQuery();
        }

        return Task.CompletedTask;
    }
}
