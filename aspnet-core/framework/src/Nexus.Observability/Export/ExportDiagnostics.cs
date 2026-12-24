using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Nexus.Observability.Configuration;

namespace Nexus.Observability.Export;

public sealed class ExportDiagnostics : IHostedService
{
    internal const int TimeoutMilliseconds = 3000;
    private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
    private readonly SignalDiagnostics traces;
    private readonly SignalDiagnostics logs;
    private readonly SignalDiagnostics metrics;

    internal ExportDiagnostics(string service)
    {
        traces = new SignalDiagnostics(service, "traces");
        logs = new SignalDiagnostics(service, "logs");
        metrics = new SignalDiagnostics(service, "metrics");
    }

    internal CancellationToken Shutdown { get { return shutdown.Token; } }

    Task IHostedService.StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    Task IHostedService.StopAsync(CancellationToken cancellationToken)
    {
        // 所有排队批次共用一个停机预算，禁止按剩余批次数叠加超时。
        shutdown.CancelAfter(TimeoutMilliseconds);
        return Task.CompletedTask;
    }

    internal void Observe(Meter meter, TelemetryPolicy policy)
    {
        // 直接使用宿主专属 Meter，读取累计值不经过日志或业务 Activity。
        var signals = new[] { traces, logs, metrics };
        policy.AllowAttribute("signal", value => value is "traces" or "logs" or "metrics");
        Instrument[] instruments =
        [
            meter.CreateObservableGauge("nexus.telemetry.queue.size", () => Read(s => s.Pending), "{item}"),
            meter.CreateObservableCounter("nexus.telemetry.export.failures", () => Read(s => s.Failures), "{batch}"),
            meter.CreateObservableCounter("nexus.telemetry.dropped", () => Read(s => s.Dropped), "{item}"),
            meter.CreateObservableGauge("nexus.telemetry.last_success", () => Read(s => s.LastSuccess?.ToUnixTimeSeconds() ?? 0), "s")
        ];
        foreach (var instrument in instruments)
            policy.AllowMetric(instrument.Name, instrument.Unit!, ["signal"]);

        IEnumerable<Measurement<long>> Read(Func<SignalDiagnostics, long> select) =>
            signals.Select(s => new Measurement<long>(select(s), new KeyValuePair<string, object?>("signal", s.Signal)));
    }

    public SignalDiagnostics Traces { get { return traces; } }
    public SignalDiagnostics Logs { get { return logs; } }
    public SignalDiagnostics Metrics { get { return metrics; } }
}
