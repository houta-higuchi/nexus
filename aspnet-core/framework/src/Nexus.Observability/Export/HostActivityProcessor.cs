using System.Diagnostics;
using Nexus.Observability.Configuration;
using Nexus.Observability.PostgreSql;
using OpenTelemetry;

namespace Nexus.Observability.Export;

internal sealed class HostActivityProcessor : BatchExportProcessor<Activity>
{
    private readonly TelemetryHost host;
    private readonly SignalDiagnostics signal;

    public HostActivityProcessor(TelemetryHost host, BaseExporter<Activity> exporter, SignalDiagnostics signal)
        : base(exporter, SignalDiagnostics.Capacity, 1000, ExportDiagnostics.TimeoutMilliseconds, 512)
    {
        this.host = host;
        this.signal = signal;
    }

    public override void OnEnd(Activity activity)
    {
        if (!activity.Recorded || !host.IsCurrent()) return;
        if (activity.Source.Name == "Npgsql" && !PostgreSqlCommands.PrepareSpan(activity)) return;
        if (signal.TryEnqueue()) base.OnEnd(activity);
    }
}
