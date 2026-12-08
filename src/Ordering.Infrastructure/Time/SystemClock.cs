using Ordering.Application.Abstractions;

namespace Ordering.Infrastructure.Time;

/// <summary>ADAPTER for <see cref="IClock"/>: the real time. Tests use a fixed clock instead.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
