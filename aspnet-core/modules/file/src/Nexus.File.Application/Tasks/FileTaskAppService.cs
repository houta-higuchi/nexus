using System.Text.Json;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Archives;
using Nexus.File.Files;
using Volo.Abp.Guids;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Tasks;

public class FileTaskAppService : ApplicationService, IFileTaskAppService
{
    private readonly ICurrentUser _user;
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly IFileTaskRepository _locks;
    private readonly IGuidGenerator _ids;
    private readonly IRepository<TaskFailure> _failures;
    private readonly IRepository<ArchiveException> _exceptions;
    private readonly IClock _clock;

    public FileTaskAppService(ICurrentUser user, IRepository<FileTask, Guid> tasks, IFileTaskRepository locks,
        IClock clock, IGuidGenerator ids, IRepository<TaskFailure> failures, IRepository<ArchiveException> exceptions)
    {
        _ids = ids;
        _failures = failures;
        _exceptions = exceptions;
        _user = user;
        _tasks = tasks;
        _locks = locks;
        _clock = clock;
    }

    private static FileTaskDto Describe(FileTask task)
    {
        long processed = task.Status == "Completed" && task.Type == "Archive" ? 1 : 0;
        string? operation = null;
        int? total = null;
        if (task.IsDirectoryDeletion())
        {
            operation = "DeleteDirectory";
            processed = task.DeletedCount();
        }
        else if (task.Type == "BatchFiles" && task.Payload != null)
        {
            using var payload = JsonDocument.Parse(task.Payload);
            operation = payload.RootElement.GetProperty("Operation").GetString();
            if (payload.RootElement.GetProperty("FileIds").ValueKind == JsonValueKind.Array)
                total = payload.RootElement.GetProperty("FileIds").GetArrayLength();
        }
        long failed = 0;
        if (task.Type is "MergeTags" or "Recalculate" or "BatchFiles" && task.Progress?.StartsWith('{') == true)
        {
            using var progress = JsonDocument.Parse(task.Progress);
            if (progress.RootElement.TryGetProperty("Failed", out var errors)) failed = errors.GetInt64();
            if (progress.RootElement.TryGetProperty("Processed", out var count)) processed = count.GetInt64();
        }
        return new FileTaskDto(task.Id, task.Type, task.Status, task.CreationTime, task.StartedAt,
            task.FinishedAt, processed, failed, task.RetryCount + task.ManualRetries, task.LastError,
            task.CanPause(), task.CanRetry(), task.CanCancel(), operation, total);
    }

    public virtual async Task<PageResultDto<FileTaskDto>> GetListAsync(TaskListInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var query = await _tasks.GetQueryableAsync();
        if (input.Type != null) query = query.Where(t => t.Type == input.Type);
        if (input.Status != null) query = query.Where(t => t.Status == input.Status);
        if (input.From is { } from) query = query.Where(t => t.CreationTime >= from.UtcDateTime);
        if (input.To is { } to) query = query.Where(t => t.CreationTime < to.UtcDateTime);
        var total = await AsyncExecuter.LongCountAsync(query, ct);
        var page = await AsyncExecuter.ToListAsync(query.OrderByDescending(t => t.CreationTime)
            .ThenByDescending(t => t.Id).Skip(offset).Take(input.PageSize), ct);
        return new PageResultDto<FileTaskDto>(total, page.Select(Describe).ToArray());
    }

    public virtual async Task<FileTaskDto> GetAsync(Guid id, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        return Describe(await _tasks.FindAsync(id, cancellationToken: ct)
            ?? throw new BusinessException(FileTaskErrorCodes.Missing));
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task ControlAsync(Guid id, string operation, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var task = await _locks.LockAsync(id, ct) ?? throw new BusinessException(FileTaskErrorCodes.Missing);
        task.Control(operation, _clock.Now);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TaskReceiptDto> BatchAsync(BatchFilesInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        if (input.Matching != null) FileSelection.Validate(input.Matching);
        var valid = input.Operation switch
        {
            "AddTags" or "RemoveTags" => input.Tags is { Length: > 0 } && !input.DirectoryId.HasValue &&
                !input.FromDirectoryId.HasValue,
            "Link" or "Unlink" => input.Tags == null && input.DirectoryId.HasValue && !input.FromDirectoryId.HasValue,
            "Delete" or "Restore" => input.Tags == null && input.DirectoryId == null && input.FromDirectoryId == null &&
                (input.Operation != "Restore" || input.Matching == null ||
                 FileSelection.IsEmpty(input.Matching)),
            "Move" => input.Tags == null && input.DirectoryId.HasValue && input.FromDirectoryId.HasValue &&
                input.DirectoryId != input.FromDirectoryId,
            _ => false
        };
        if (!valid || input.DirectoryId == Guid.Empty || input.FromDirectoryId == Guid.Empty ||
            (input.FileIds == null) == (input.Matching == null) ||
            input.FileIds is { Length: 0 or > 1000 } || input.FileIds?.Contains(Guid.Empty) == true)
            throw new BusinessException(FileTaskErrorCodes.Invalid);
        input.FileIds = input.FileIds?.Distinct().Order().ToArray();
        var task = FileTask.Batch(_ids.Create(), JsonSerializer.Serialize(input));
        await _tasks.InsertAsync(task, cancellationToken: ct);
        return new TaskReceiptDto(task.Id);
    }

    public virtual async Task<PageResultDto<TaskFailureDto>> GetFailuresAsync(Guid id, PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var offset = input.GetOffset();
        var task = await _tasks.FindAsync(id, cancellationToken: ct)
            ?? throw new BusinessException(FileTaskErrorCodes.Missing);
        var query = task.Type is "Recalculate" or "Archive"
            ? (await _exceptions.GetQueryableAsync()).Where(e => e.TaskId == id).OrderBy(e => e.FileId)
                .ThenBy(e => e.RuleId).Select(e => new TaskFailureDto(e.FileId, e.Error, e.RuleId))
            : (await _failures.GetQueryableAsync()).Where(f => f.TaskId == id).OrderBy(f => f.FileId)
                .Select(f => new TaskFailureDto(f.FileId, f.Error, null));
        return new PageResultDto<TaskFailureDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.Skip(offset).Take(input.PageSize), ct));
    }
}
