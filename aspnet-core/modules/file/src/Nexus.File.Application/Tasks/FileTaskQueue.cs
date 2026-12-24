using System.Data.Common;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;
using Nexus.File.Files;

namespace Nexus.File.Tasks;

public sealed class FileTaskQueue : ITransientDependency
{
    private readonly IFileTaskRepository _tasks;
    private readonly IUnitOfWorkManager _units;
    private readonly IFileOperationContext _operations;

    public FileTaskQueue(IFileOperationContext operations, IFileTaskRepository tasks, IUnitOfWorkManager units)
    {
        _operations = operations;
        _tasks = tasks;
        _units = units;
    }

    public async Task<FileTask[]> ClaimAsync(FileTaskGroup group, int limit, TimeSpan duration, CancellationToken ct)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var tasks = await _tasks.ClaimAsync(group, limit, duration, ct);
        await unit.CompleteAsync(ct);
        return tasks;
    }

    public async Task<bool> RenewAsync(FileTask task, TimeSpan duration, CancellationToken ct)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var renewed = await _tasks.RenewAsync(task, duration, ct);
        await unit.CompleteAsync(ct);
        return renewed;
    }

    public async Task<bool> CommitAsync(FileTask task, Func<CancellationToken, Task> write,
        CancellationToken ct, string? checkpoint = null)
    {
        return await CommitBatchAsync(task, async token =>
        {
            await write(token);
            return checkpoint;
        }, ct);
    }

    public async Task<bool> CommitBatchAsync(FileTask task, Func<CancellationToken, Task<string?>> write,
        CancellationToken ct)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        if (task.Type is "BatchFiles" or "MergeTags")
            await _operations.SetAsync(task.CreatorId, ct);
        var checkpoint = await write(ct);
        await unit.SaveChangesAsync(ct);
        // 业务写入与执行令牌检查使用同一短事务。失租时释放工作单元，撤销本批全部写入。
        if (!await _tasks.CommitAsync(task, checkpoint, ct)) return false;
        await unit.CompleteAsync(ct);
        return true;
    }

    public async Task FailAsync(FileTask task, Exception error, Func<CancellationToken, Task> write,
        CancellationToken ct)
    {
        var transient = IsTransient(error);
        var reason = (error as BusinessException)?.Code ?? error.GetType().Name;
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        await write(ct);
        await unit.SaveChangesAsync(ct);
        if (await _tasks.FailAsync(task, reason, task.RetryDelay(task.RetryCount, transient), ct))
            await unit.CompleteAsync(ct);
    }

    private static bool IsTransient(Exception? error)
    {
        // 数据库和 HTTP 客户端通常在连接异常外层附加可重试信息。
        while (error != null)
        {
            switch (error)
            {
                case BusinessException:
                    return false;
                case DbException database:
                    return database.IsTransient;
                case HttpRequestException request:
                    return request.StatusCode == null || (int)request.StatusCode is 408 or 429 or >= 500;
                case TimeoutException or IOException or System.Net.Sockets.SocketException:
                    return true;
            }
            error = error.InnerException;
        }
        return false;
    }
}
