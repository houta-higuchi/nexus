using System.Text.Json;
using Nexus.File.Tasks;

namespace Nexus.File.Tags;

public sealed class MergeTagsHandler : IFileTaskHandler
{
    private readonly TagMergeManager _manager;
    private readonly FileTaskQueue _queue;

    public MergeTagsHandler(TagMergeManager manager, FileTaskQueue queue)
    {
        _manager = manager;
        _queue = queue;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.MergeTags;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        var progress = JsonSerializer.Deserialize<MergeProgress>(task.Progress!)!;
        int? count = null;
        do
        {
            if (!await _queue.CommitBatchAsync(task, async token =>
            {
                count = await _manager.TransferAsync(task.TargetId, progress.TargetId, token);
                progress = new MergeProgress(progress.TargetId, progress.Processed + count.GetValueOrDefault());
                return JsonSerializer.Serialize(progress);
            }, ct)) throw new InvalidOperationException("标签合并已失去租约。");
        } while (count.HasValue);
    }

    public Task CommitAsync(FileTask task, CancellationToken ct) =>
        _manager.FinishAsync(task.Id, task.TargetId, JsonSerializer.Deserialize<MergeProgress>(task.Progress!)!.TargetId, ct);
}
