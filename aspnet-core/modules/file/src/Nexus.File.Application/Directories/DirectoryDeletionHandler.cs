using Nexus.File.Tasks;

namespace Nexus.File.Directories;

public sealed class DirectoryDeletionHandler
{
    private readonly IDirectoryRepository _tree;
    private readonly FileTaskQueue _queue;

    public DirectoryDeletionHandler(IDirectoryRepository tree, FileTaskQueue queue)
    {
        _tree = tree;
        _queue = queue;
    }

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        var processed = task.DeletedCount();
        var count = 0;
        do
        {
            if (!await _queue.CommitBatchAsync(task, async token =>
            {
                count = await _tree.DeleteBatchAsync(task.TargetId, token);
                processed += count;
                return FormattableString.Invariant($"DeleteDirectory:{processed}");
            }, ct)) throw new InvalidOperationException("目录删除任务已失去租约。");
        } while (count > 0);
    }
}
