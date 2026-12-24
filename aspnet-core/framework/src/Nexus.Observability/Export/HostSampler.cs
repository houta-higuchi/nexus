using Nexus.Observability.Configuration;
using OpenTelemetry.Trace;

namespace Nexus.Observability.Export;

internal sealed class HostSampler : Sampler
{
    private readonly TelemetryHost host;
    private readonly TraceIdRatioBasedSampler sampler;

    public HostSampler(TelemetryHost host, double samplingRatio)
    {
        this.host = host;
        sampler = new TraceIdRatioBasedSampler(samplingRatio);
    }

    public override SamplingResult ShouldSample(in SamplingParameters parameters) =>
        host.IsCurrent() ? sampler.ShouldSample(parameters) : new SamplingResult(SamplingDecision.Drop);
}
