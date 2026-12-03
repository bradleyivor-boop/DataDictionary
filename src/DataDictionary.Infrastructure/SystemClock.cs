using DataDictionary.Application.Abstractions;

namespace DataDictionary.Infrastructure;

/// <summary>Production clock. Wraps <see cref="TimeProvider"/> so no banned system-clock property is used.</summary>
public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();
}
