using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Nexus.Observability.Configuration;

namespace Nexus.Observability.Export;

// 在 SDK 聚合前按宿主和已批准的标签值分流。每个 Provider 仅订阅自身的 Meter。
internal sealed class HostMetrics : IHostedService, IDisposable
{
    private readonly TelemetryHost host;
    private readonly TelemetryPolicy policy;
    private readonly Meter meter;
    private readonly MeterListener listener = new MeterListener();

    public HostMetrics(TelemetryHost host, TelemetryPolicy policy, string name, ExportDiagnostics diagnostics)
    {
        this.host = host;
        this.policy = policy;
        meter = new Meter(name);
        diagnostics.Observe(meter, policy);
        listener.InstrumentPublished = Subscribe;
        listener.SetMeasurementEventCallback<byte>(Record);
        listener.SetMeasurementEventCallback<short>(Record);
        listener.SetMeasurementEventCallback<int>(Record);
        listener.SetMeasurementEventCallback<long>(Record);
        listener.SetMeasurementEventCallback<float>(Record);
        listener.SetMeasurementEventCallback<double>(Record);
        listener.SetMeasurementEventCallback<decimal>(Record);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        listener.Start();
        return Task.CompletedTask;
    }

    private void Subscribe(Instrument source, MeterListener target)
    {
        if (!source.Meter.Name.StartsWith("Nexus.", StringComparison.Ordinal) || source.IsObservable ||
            !policy.Instruments.TryGetValue(source.Name, out var definition)) return;
        var instrument = Create<byte>() ?? Create<short>() ?? Create<int>() ?? Create<long>() ??
            Create<float>() ?? Create<double>() ?? Create<decimal>();
        if (instrument != null) target.EnableMeasurementEvents(source, instrument);

        Instrument? Create<T>() where T : struct => source switch
        {
            Counter<T> => meter.CreateCounter<T>(source.Name, definition.Unit),
            Histogram<T> => meter.CreateHistogram<T>(source.Name, definition.Unit),
            Gauge<T> => meter.CreateGauge<T>(source.Name, definition.Unit),
            UpDownCounter<T> => meter.CreateUpDownCounter<T>(source.Name, definition.Unit),
            _ => null
        };
    }

    private void Record<T>(Instrument source, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? target)
        where T : struct
    {
        if (!host.IsCurrent()) return;
        var keys = policy.Instruments[source.Name].Keys;
        var safe = new TagList();
        foreach (var (key, data) in tags)
            if (data != null && keys.Contains(key) && policy.Attributes.TryGetValue(key, out var accepts) && accepts(data))
                safe.Add(key, data);
        switch (target)
        {
            case Counter<T> counter: counter.Add(value, safe); break;
            case Histogram<T> histogram: histogram.Record(value, safe); break;
            case Gauge<T> gauge: gauge.Record(value, safe); break;
            case UpDownCounter<T> delta: delta.Add(value, safe); break;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose()
    {
        listener.Dispose();
        meter.Dispose();
    }
}
