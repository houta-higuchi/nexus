using System.Threading.Channels;

namespace Nexus.BackgroundWorkers.Tests.Scheduling;

internal sealed class JobRuns
{
    private readonly Channel<ProbeJob> runs = Channel.CreateUnbounded<ProbeJob>();

    public JobRuns()
    {
    }

    public void Started(ProbeJob job) => runs.Writer.TryWrite(job);

    public Task<ProbeJob> NextAsync() => runs.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
}
