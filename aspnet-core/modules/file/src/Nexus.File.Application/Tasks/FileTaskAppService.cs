using Nexus.File.Permissions;
using System.Text.Json;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Archives;
using Nexus.File.Files;
using Volo.Abp.Guids;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Application.Services;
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
    private readonly BatchAuthorization _authorization;
    private readonly IFileBatchRequest _request;
    private readonly IFileEntry _entry;

    public FileTaskAppService(ICurrentUser user, IRepository<FileTask, Guid> tasks, IFileTaskRepository locks,
        IClock clock, IGuidGenerator ids, IRepository<TaskFailure> failures, IRepository<ArchiveException> exceptions,
        BatchAuthorization authorization, IFileBatchRequest request, IFileEntry entry)
    {
        _authorization = authorization;
        _request = request;
        _entry = entry;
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
        _user.RequireFileAccess();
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
        _user.RequireFileAccess();
        var task = await _tasks.FindAsync(id, cancellationToken: ct);
        if (task == null || _entry.GetOperation() != null &&
            (task.CreatorId != _user.Id || task.Type != "BatchFiles" || task.InitiatorProof() == null))
            throw new BusinessException(FileTaskErrorCodes.Missing);
        return Describe(task);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task ControlAsync(Guid id, string operation, CancellationToken ct)
    {
        _user.RequireFileAccess();
        // Do not hold the task's lease row lock during a remote decision. Recheck its binding after locking.
        string? authorizedPayload = null;
        var restart = operation is "retry" or "resume";
        if (_authorization.Enabled && restart)
        {
            var candidates = (await _tasks.GetQueryableAsync())
                .Where(t => t.Id == id && t.Type == "BatchFiles" && t.CreatorId == _user.Id);
            authorizedPayload = (await AsyncExecuter.ToArrayAsync(candidates.Select(t => t.Payload), ct)).SingleOrDefault();
            if (authorizedPayload != null)
            {
                var action = JsonSerializer.Deserialize<BatchFilesInput>(authorizedPayload)!.Operation;
                await _request.RequireAsync(_user.GetId(), action, id, ct);
            }
        }

        var task = await _locks.LockAsync(id, ct) ?? throw new BusinessException(FileTaskErrorCodes.Missing);
        if (task.Type == "BatchFiles" && task.Payload != null &&
            (_authorization.Enabled || task.InitiatorProof() != null) &&
            (!_authorization.Enabled || task.CreatorId != _user.Id || task.InitiatorProof() == null ||
                restart && task.Payload != authorizedPayload))
            throw new BusinessException(FileTaskErrorCodes.Denied);
        task.Control(operation, _clock.Now);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<TaskReceiptDto> BatchAsync(BatchFilesInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        input.ValidateRequest();
        input.FileIds = input.FileIds?.Distinct().Order().ToArray();
        var task = FileTask.Batch(_ids.Create(), JsonSerializer.Serialize(input));
        if (_authorization.Enabled)
        {
            var token = await _request.RequireAsync(_user.GetId(), input.Operation, null, ct);
            await _authorization.BindAsync(task, input.Operation, token, ct);
        }
        await _tasks.InsertAsync(task, cancellationToken: ct);
        return new TaskReceiptDto(task.Id);
    }

    public virtual async Task<PageResultDto<TaskFailureDto>> GetFailuresAsync(Guid id, PageInput input, CancellationToken ct)
    {
        _user.RequireFileAccess();
        var offset = input.GetOffset();
        var task = await _tasks.FindAsync(id, cancellationToken: ct)
            ?? throw new BusinessException(FileTaskErrorCodes.Missing);
        var restricted = task.Type == "BatchFiles" && task.Payload != null &&
            (_authorization.Enabled || task.InitiatorProof() != null);
        if (restricted && task.CreatorId != _user.Id) throw new BusinessException(FileTaskErrorCodes.Denied);
        var query = task.Type is "Recalculate" or "Archive"
            ? (await _exceptions.GetQueryableAsync()).Where(e => e.TaskId == id).OrderBy(e => e.FileId)
                .ThenBy(e => e.RuleId).Select(e => new TaskFailureDto(e.FileId, e.Error, e.RuleId))
            : (await _failures.GetQueryableAsync()).Where(f => f.TaskId == id).OrderBy(f => f.FileId)
                .Select(f => new TaskFailureDto(restricted ? Guid.Empty : f.FileId,
                    restricted ? FileTaskErrorCodes.Partial : f.Error, null));
        return new PageResultDto<TaskFailureDto>(await AsyncExecuter.LongCountAsync(query, ct),
            await AsyncExecuter.ToListAsync(query.Skip(offset).Take(input.PageSize), ct));
    }
}
