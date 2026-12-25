using System.Text.Json;
using Microsoft.Extensions.Options;
using Nexus.File.Tasks;
using Volo.Abp.Uow;

namespace Nexus.File.Archives;

public class ArchiveHandler : IFileTaskHandler
{
    private readonly IArchiveRepository _archive;
    private readonly FileTaskQueue _queue;
    private readonly IUnitOfWorkManager _units;
    private readonly int _size;

    public ArchiveHandler(IArchiveRepository archive, FileTaskQueue queue, IUnitOfWorkManager units,
        IOptions<ArchiveOptions> options)
    {
        _archive = archive;
        _queue = queue;
        _units = units;
        _size = options.Value.BatchSize;
    }

    public virtual FileTaskGroup GetGroup() => FileTaskGroup.Archive;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        var progress = GetGroup() == FileTaskGroup.Archive ? null :
            JsonSerializer.Deserialize<ArchiveProgress>(task.Progress!) ?? throw new InvalidOperationException("缺少重算进度。");
        while (true)
        {
            ArchivePlan[] plans;
            using (var batch = _units.Begin(requiresNew: true, isTransactional: false))
            {
                plans = await _archive.ReadAsync(task, progress, _size, ct);
                if (plans.Length == 0) return;
                await _archive.ApplyAsync(task, plans, ct);
                await batch.CompleteAsync(ct);
            }
            if (progress == null)
            {
                var snapshot = JsonSerializer.Serialize(new
                {
                    plans[0].TagRevision,
                    Rules = plans.ToDictionary(p => p.RuleId, p => p.Revision)
                });
                if (!await _queue.CommitAsync(task, _ => Task.CompletedTask, ct, snapshot))
                    throw new InvalidOperationException("归档任务已失去租约。");
                return;
            }
            progress = new ArchiveProgress(progress.Revision, plans[^1].FileId, progress.Processed + plans.Length,
                plans[^1].TagRevision);
            if (!await _queue.CommitAsync(task, _ => Task.CompletedTask, ct, JsonSerializer.Serialize(progress)))
                throw new InvalidOperationException("重算任务已失去租约。");
        }
    }

    public Task CommitAsync(FileTask task, CancellationToken ct)
    {
        if (GetGroup() != FileTaskGroup.Recalculate) return Task.CompletedTask;
        var progress = JsonSerializer.Deserialize<ArchiveProgress>(task.Progress!)!;
        return _archive.FinishDeletionAsync(task.TargetId, progress.Revision, ct);
    }
}
