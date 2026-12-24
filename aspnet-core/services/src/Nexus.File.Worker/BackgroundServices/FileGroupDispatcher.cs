using Autofac.Features.OwnedInstances;
using Nexus.File.Tasks;

namespace Nexus.File.Worker.BackgroundServices;

internal sealed class FileGroupDispatcher
{
    private readonly FileSchedule _schedule;
    private readonly FileTaskQueue _queue;
    private readonly Func<Owned<FileTaskRunner>> _create;
    private readonly IEnumerable<IFileTaskHandler> _handlers;

    public FileGroupDispatcher(FileSchedule schedule, FileTaskQueue queue, Func<Owned<FileTaskRunner>> create,
        IEnumerable<IFileTaskHandler> handlers)
    {
        _schedule = schedule;
        _queue = queue;
        _create = create;
        _handlers = handlers;
    }

    public async Task DispatchAsync(FileTaskGroup group, CancellationToken ct)
    {
        var handler = _handlers.SingleOrDefault(h => h.GetGroup() == group);
        if (handler == null) return;
        await handler.ScheduleAsync(ct);
        var batch = await _queue.ClaimAsync(group, _schedule.Limit(group), _schedule.Lease, ct);
        await Task.WhenAll(batch.Select(async task =>
        {
            await using var runner = _create();
            await runner.Value.RunAsync(group, task, ct);
        }));
    }
}
