using DataDictionary.Infrastructure;
using Shouldly;

namespace DataDictionary.Application.Tests;

public class ClockTests
{
    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void UT_CLK_01_SystemClock_returns_UTC_from_the_injected_provider()
    {
        var fixedNow = new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.Zero);
        var clock = new SystemClock(new FixedTimeProvider(fixedNow));

        clock.UtcNow.ShouldBe(fixedNow);
        clock.UtcNow.Offset.ShouldBe(TimeSpan.Zero);
    }
}
