using Nexus.File.Tasks;

namespace Nexus.File.Directories;

public sealed class DirectoryDeletionHandler : IFileTaskHandler
{
    private readonly IDirectoryRepository _tree;
    private readonly FileTaskQueue _queue;

    public DirectoryDeletionHandler(IDirectoryRepository tree, FileTaskQueue queue)
    {
        _tree = tree;
        _queue = queue;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.BatchFiles;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        if (task.Progress != "DeleteDirectory") throw new InvalidOperationException("未知的批量操作。");
        var remaining = true;
        while (remaining)
        {
            if (!await _queue.CommitAsync(task, async token =>
            {
                remaining = await _tree.DeleteBatchAsync(task.FileId, token);
            }, ct, task.Progress))
                throw new InvalidOperationException("目录删除任务已失去租约。");
        }
    }

    public Task CommitAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;
}
