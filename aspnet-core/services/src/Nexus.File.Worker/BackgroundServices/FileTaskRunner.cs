using Nexus.File.Tasks;

namespace Nexus.File.Worker.BackgroundServices;

internal sealed class FileTaskRunner
{
    private readonly FileSchedule _schedule;
    private readonly FileTaskQueue _queue;
    private readonly IEnumerable<IFileTaskHandler> _handlers;

    public FileTaskRunner(FileSchedule schedule, FileTaskQueue queue, IEnumerable<IFileTaskHandler> handlers)
    {
        _schedule = schedule;
        _queue = queue;
        _handlers = handlers;
    }

    public async Task RunAsync(FileTaskGroup group, FileTask task, CancellationToken ct)
    {
        var handler = _handlers.Single(h => h.GetGroup() == group);
        using var active = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var renewal = RenewAsync(task, active);
        try
        {
            await handler.PrepareAsync(task, active.Token);
            await _queue.CommitAsync(task, token => handler.CommitAsync(task, token), active.Token);
        }
        catch (Exception error) when (!active.IsCancellationRequested)
        {
            await _queue.FailAsync(task, error, token => handler.FailedAsync(task, error, token), active.Token);
        }
        finally
        {
            await active.CancelAsync();
            await renewal;
        }
    }

    private async Task RenewAsync(FileTask task, CancellationTokenSource active)
    {
        using var timer = new PeriodicTimer(_schedule.Lease / 3);
        try
        {
            while (await timer.WaitForNextTickAsync(active.Token))
                if (!await _queue.RenewAsync(task, _schedule.Lease, active.Token)) break;
        }
        catch (OperationCanceledException) when (active.IsCancellationRequested)
        {
        }
        finally
        {
            await active.CancelAsync();
        }
    }
}
