namespace Nexus.Observability.Export;

public sealed class SignalDiagnostics
{
    internal const int Capacity = 2048;
    private int pending;
    private readonly string service;
    private readonly string signal;
    private long failures;
    private long dropped;
    private long lastFailure;
    private long lastSuccess;
    private long reportedDrops;
    private long lastWarning;
    private long lastRecovery;
    private bool failed;

    internal SignalDiagnostics(string service, string signal)
    {
        this.service = service;
        this.signal = signal;
    }

    public string Signal { get { return signal; } }
    public int Pending { get { return Volatile.Read(ref pending); } }
    public long Failures { get { return Interlocked.Read(ref failures); } }
    public long Dropped { get { return Interlocked.Read(ref dropped); } }
    public DateTimeOffset? LastFailure { get { return Timestamp(Interlocked.Read(ref lastFailure)); } }
    public DateTimeOffset? LastSuccess { get { return Timestamp(Interlocked.Read(ref lastSuccess)); } }

    private static DateTimeOffset? Timestamp(long ticks) => ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);

    // 在 SDK 批处理器之前预留槽位，满时立即丢弃，不在业务线程打印或等待。
    internal bool TryEnqueue()
    {
        var current = Pending;
        while (current < Capacity)
        {
            var observed = Interlocked.CompareExchange(ref pending, current + 1, current);
            if (observed == current) return true;
            current = observed;
        }
        Interlocked.Increment(ref dropped);
        return false;
    }

    internal void Dequeue(int count) => Interlocked.Add(ref pending, -count);

    internal void Complete(bool success, long count)
    {
        var now = DateTimeOffset.UtcNow;
        if (success)
        {
            Interlocked.Exchange(ref lastSuccess, now.Ticks);
            if (failed) Report(now, "recovered", ref lastRecovery);
            else if (Dropped != reportedDrops) Report(now, "overloaded", ref lastWarning);
        }
        else
        {
            Interlocked.Add(ref dropped, count);
            Interlocked.Exchange(ref lastFailure, now.Ticks);
            Interlocked.Increment(ref failures);
            Report(now, "failed", ref lastWarning);
        }
        failed = !success;
    }

    // 每种信号仅有一个发送线程。故障与恢复分别限频，不通过 ILogger 回送给同一出口。
    private void Report(DateTimeOffset now, string state, ref long previous)
    {
        if (now.Ticks - previous < TimeSpan.FromSeconds(30).Ticks) return;
        previous = now.Ticks;
        reportedDrops = Dropped;
        try
        {
            Console.Error.WriteLine(
                $"{now:O} Nexus.Observability service={service} signal={signal} state={state} pending={Pending} failures={Failures} dropped={reportedDrops}");
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            // 标准错误流关闭时，进程内计数仍可读取。
        }
    }
}
