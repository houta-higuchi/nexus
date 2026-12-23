namespace Nexus.TestBase.Timing;

public sealed class TestClock : TimeProvider
{
    private readonly DateTimeOffset _start;
    private long _ticks;

    public TestClock() : this(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
    {
    }

    public TestClock(DateTimeOffset start)
    {
        _start = start.ToUniversalTime();
    }

    public TimeSpan Elapsed
    {
        get { return TimeSpan.FromTicks(Interlocked.Read(ref _ticks)); }
        set { Interlocked.Exchange(ref _ticks, value.Ticks); }
    }

    public override DateTimeOffset GetUtcNow() => _start + Elapsed;
}
