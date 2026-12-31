using Volo.Abp.Timing;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Nexus.File.Directories;
using Nexus.File.Tags;
using Nexus.File.Files;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.Uow;

namespace Nexus.File.Tasks;

public sealed class BatchFilesHandler : IFileTaskHandler
{
    private readonly DirectoryDeletionHandler _deletion;
    private readonly DirectoryManager _directories;
    private readonly FileTaskQueue _queue;
    private readonly IRepository<TaskFailure> _failures;
    private readonly IUnitOfWorkManager _units;
    private readonly IAsyncQueryableExecuter _query;
    private readonly IFileDirectoryRepository _locations;
    private readonly FileTagManager _tags;
    private readonly FileSelection _selection;
    private readonly int _size;
    private readonly IRecycleRepository _bin;
    private readonly IClock _clock;
    private readonly BatchAuthorization _authorization;
    private readonly IFileOperationContext _operations;

    public BatchFilesHandler(DirectoryDeletionHandler deletion, DirectoryManager directories, FileTaskQueue queue,
        IRepository<TaskFailure> failures, IUnitOfWorkManager units, IAsyncQueryableExecuter query,
        IOptions<BatchFilesOptions> options, IFileDirectoryRepository locations, FileSelection selection,
        FileTagManager tags, IRecycleRepository bin, IClock clock, BatchAuthorization authorization,
        IFileOperationContext operations)
    {
        _operations = operations;
        _authorization = authorization;
        _bin = bin;
        _clock = clock;
        _tags = tags;
        _selection = selection;
        _locations = locations;
        _deletion = deletion;
        _directories = directories;
        _queue = queue;
        _failures = failures;
        _units = units;
        _query = query;
        _size = options.Value.BatchSize;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.BatchFiles;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        if (task.IsDirectoryDeletion())
        {
            await _deletion.PrepareAsync(task, ct);
            return;
        }
        var input = JsonSerializer.Deserialize<BatchFilesInput>(task.Payload!)!;
        await _authorization.RunAsync(task, input, ids => ProcessAsync(task, input, ids, ct), ct);
    }

    private async Task ProcessAsync(FileTask task, BatchFilesInput input, Guid[]? permitted, CancellationToken ct)
    {
        var allowed = permitted?.ToHashSet();
        var progress = JsonSerializer.Deserialize<BatchProgress>(task.Progress!)!;
        while (true)
        {
            var files = await NextAsync(task, input, progress, permitted, ct);
            if (files.Length == 0) break;
            foreach (var fileId in files)
            {
                var success = new BatchProgress(fileId, progress.Processed + (progress.Retrying ? 0 : 1),
                    progress.Failed - (progress.Retrying ? 1 : 0), progress.Retrying);
                try
                {
                    if (!await _queue.CommitAsync(task, async token =>
                    {
                        // The grant names immutable file IDs. Actual writes still lock the original row in this unit.
                        if (allowed != null && !allowed.Contains(fileId))
                            throw new BusinessException(UploadErrorCodes.FileMissing);
                        // 仅在已核验的逐文件移除请求内标记人工编辑。批量任务的操作者身份本身不足以撤回来源。
                        var allowProtectedRemoval = input.Operation == "RemoveTags" && allowed != null;
                        if (allowProtectedRemoval)
                            await _operations.SetAsync(task.CreatorId, token, manualTagEdit: true);
                        await ApplyAsync(fileId, input, task.CreatorId, allowProtectedRemoval, token);
                        if (progress.Retrying)
                            await _failures.DeleteAsync(f => f.TaskId == task.Id && f.FileId == fileId, cancellationToken: token);
                    }, ct, JsonSerializer.Serialize(success))) throw new InvalidOperationException("批量操作已失去租约。");
                    progress = success;
                }
                catch (BusinessException error) when (error.Code != null)
                {
                    // 先回滚单文件事务（包括移动中已移除的原来源），再提交错误和游标。
                    progress = new BatchProgress(fileId, success.Processed, success.Failed + 1, progress.Retrying);
                    if (!await _queue.CommitAsync(task, async token =>
                    {
                        if (progress.Retrying)
                            (await _failures.GetAsync(f => f.TaskId == task.Id && f.FileId == fileId,
                                cancellationToken: token)).Update(error.Code);
                        else
                            await _failures.InsertAsync(new TaskFailure(task.Id, fileId, error.Code), cancellationToken: token);
                    }, ct, JsonSerializer.Serialize(progress))) throw new InvalidOperationException("批量操作已失去租约。");
                }
            }
        }
        if (progress.Failed > 0) throw new BusinessException(FileTaskErrorCodes.Partial);
    }

    private async Task<Guid[]> NextAsync(FileTask task, BatchFilesInput input, BatchProgress progress,
        Guid[]? permitted, CancellationToken ct)
    {
        var after = progress.Cursor ?? Guid.Empty;
        if (!progress.Retrying && input.FileIds != null)
            return input.FileIds!.Where(id => id.CompareTo(after) > 0).Take(_size).ToArray();
        using var read = _units.Begin(requiresNew: true, isTransactional: false);
        var ids = progress.Retrying
            ? (await _failures.GetQueryableAsync()).Where(f => f.TaskId == task.Id).Select(f => f.FileId)
            : input.Operation == "Restore"
            ? (await _bin.DeletedAsync()).Where(f => f.DeletionTime <= task.CreationTime).Select(f => f.Id)
            : (await _selection.MatchAsync(input.Matching!, ct)).Files.Where(f => f.CreationTime <= task.CreationTime)
                .Select(f => f.Id);
        if (!progress.Retrying && permitted != null)
            ids = ids.Where(id => permitted.Contains(id));
        var page = await _query.ToArrayAsync(ids.Where(id => id.CompareTo(after) > 0).OrderBy(id => id).Take(_size), ct);
        await read.CompleteAsync(ct);
        return page;
    }

    private Task ApplyAsync(Guid fileId, BatchFilesInput input, Guid? actor, bool allowProtectedRemoval,
        CancellationToken ct) =>
        input.Operation switch
        {
            "AddTags" or "RemoveTags" => _tags.ChangeAsync(fileId, TagSelection.Map(input.Tags),
                input.Operation == "AddTags", ct, allowProtectedRemoval),
            "Link" or "Unlink" => _locations.SetSourceAsync(fileId, input.DirectoryId!.Value, null, input.Operation == "Link", ct),
            "Delete" => _bin.DeleteAsync(fileId, actor, _clock.Now, ct),
            "Restore" => _bin.RestoreAsync(fileId, ct),
            "Move" => _directories.MoveAsync(fileId, input.FromDirectoryId!.Value, input.DirectoryId!.Value, ct),
            _ => throw new BusinessException(FileTaskErrorCodes.Invalid)
        };

    public Task CommitAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;
}
