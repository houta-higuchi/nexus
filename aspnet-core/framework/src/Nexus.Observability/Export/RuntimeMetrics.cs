using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Nexus.Observability.Configuration;

namespace Nexus.Observability.Export;

internal sealed class RuntimeMetrics : BackgroundService
{
    private static readonly Meter Meter = new Meter("Nexus.Runtime");
    private static readonly Gauge<double> Cpu = Meter.CreateGauge<double>("process.cpu.utilization", "1");
    private static readonly Gauge<long> Memory = Meter.CreateGauge<long>("process.memory.usage", "By");
    private static readonly Gauge<long> Heap = Meter.CreateGauge<long>("nexus.runtime.gc.heap.size", "By");
    private static readonly Gauge<long> Collections = Meter.CreateGauge<long>("nexus.runtime.gc.collections", "{collection}");
    private static readonly Gauge<long> Threads = Meter.CreateGauge<long>("dotnet.thread_pool.thread.count", "{thread}");
    private readonly TelemetryHost host;
    private readonly TimeSpan interval;

    public RuntimeMetrics(TelemetryHost host, TimeSpan interval)
    {
        this.host = host;
        this.interval = interval;
    }

    internal static void Configure(TelemetryPolicy policy)
    {
        foreach (var instrument in new Instrument[] { Cpu, Memory, Heap, Collections, Threads })
            policy.AllowMetric(instrument.Name, instrument.Unit!, []);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var owner = host.Enter();
        using var timer = new PeriodicTimer(interval);
        var timestamp = Stopwatch.GetTimestamp();
        var cpuTime = Environment.CpuUsage.TotalTime;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var now = Stopwatch.GetTimestamp();
            var current = Environment.CpuUsage.TotalTime;
            var elapsed = Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
            Cpu.Record(Math.Clamp((current - cpuTime).TotalSeconds / elapsed / Environment.ProcessorCount, 0, 1));
            timestamp = now;
            cpuTime = current;
            Memory.Record(Environment.WorkingSet);
            Heap.Record(GC.GetTotalMemory(false));
            Collections.Record(GC.CollectionCount(0));
            Threads.Record(ThreadPool.ThreadCount);
        }
    }
}
