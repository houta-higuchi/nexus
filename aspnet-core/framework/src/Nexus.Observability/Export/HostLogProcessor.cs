using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Nexus.Observability.Export;

internal sealed class HostLogProcessor : BatchLogRecordExportProcessor
{
    private readonly SignalDiagnostics signal;

    public HostLogProcessor(BaseExporter<LogRecord> exporter, SignalDiagnostics signal)
        : base(exporter, SignalDiagnostics.Capacity, 1000, ExportDiagnostics.TimeoutMilliseconds, 512)
    {
        this.signal = signal;
    }

    public override void OnEnd(LogRecord data)
    {
        if (signal.TryEnqueue()) base.OnEnd(data);
    }
}
