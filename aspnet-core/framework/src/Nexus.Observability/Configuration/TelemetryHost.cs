using Microsoft.Extensions.Hosting;

namespace Nexus.Observability.Configuration;

// ActivitySource 与 Meter 在进程内广播。多宿主共享诊断源时，
// 只允许当前执行上下文所属的宿主采集。无归属的多宿主信号不导出。
public sealed class TelemetryHost : IHostedService, IDisposable
{
    private static readonly AsyncLocal<TelemetryHost?> Current = new AsyncLocal<TelemetryHost?>();
    private static int active;
    private int started;

    internal TelemetryHost()
    {
    }

    public IDisposable Enter()
    {
        var scope = new Scope(Current.Value);
        Current.Value = this;
        return scope;
    }

    internal bool IsCurrent()
    {
        return Current.Value == null ? Volatile.Read(ref active) == 1 : Current.Value == this;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref started, 1) == 0) Interlocked.Increment(ref active);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref started, 0) == 1) Interlocked.Decrement(ref active);
    }

    private sealed class Scope : IDisposable
    {
        private readonly TelemetryHost? previous;

        public Scope(TelemetryHost? previous)
        {
            this.previous = previous;
        }

        public void Dispose() => Current.Value = previous;
    }
}
