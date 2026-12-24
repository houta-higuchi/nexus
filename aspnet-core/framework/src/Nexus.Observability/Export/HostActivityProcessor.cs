using System.Diagnostics;
using Nexus.Observability.Configuration;
using OpenTelemetry;

namespace Nexus.Observability.Export;

internal sealed class HostActivityProcessor : BatchExportProcessor<Activity>
{
    private readonly TelemetryHost host;

    public HostActivityProcessor(TelemetryHost host, BaseExporter<Activity> exporter)
        : base(exporter, 2048, 1000, 3000, 512)
    {
        this.host = host;
    }

    public override void OnEnd(Activity activity)
    {
        if (activity.Recorded && host.IsCurrent()) base.OnEnd(activity);
    }
}
