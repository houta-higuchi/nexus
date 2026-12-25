using System.Text.Json;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Linq;
using Nexus.File.Uploads;
using Microsoft.Extensions.Options;
using Nexus.File.Storage;
using Nexus.File.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Nexus.File.Files;

public sealed class CleanupHandler : IFileTaskHandler
{
    private readonly ILogger<CleanupHandler> _log;
    private readonly ICleanupRepository _cleanup;
    private readonly FileTaskQueue _queue;
    private readonly IUnitOfWorkManager _units;
    private readonly FileRetention _policy;
    private readonly IClock _clock;
    private readonly IRepository<StorageInstance, Guid> _instances;
    private readonly IFileStorageProvider _storage;
    private readonly IRecycleRepository _bin;
    private readonly IAsyncQueryableExecuter _query;
    private readonly UploadRetention _upload;

    public CleanupHandler(ILogger<CleanupHandler> log, IRecycleRepository bin, IAsyncQueryableExecuter query,
        IOptions<UploadRetention> upload,
        ICleanupRepository cleanup, FileTaskQueue queue, IUnitOfWorkManager units,
        IOptions<FileRetention> policy, IClock clock, IRepository<StorageInstance, Guid> instances, IFileStorageProvider storage)
    {
        _log = log;
        _bin = bin;
        _query = query;
        _upload = upload.Value;
        _cleanup = cleanup;
        _queue = queue;
        _units = units;
        _policy = policy.Value;
        _clock = clock;
        _instances = instances;
        _storage = storage;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.Cleanup;

    public async Task ScheduleAsync(CancellationToken ct)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        await _cleanup.ScheduleAsync(TimeSpan.FromSeconds(_policy.IntervalSeconds), ct);
        await unit.CompleteAsync(ct);
    }

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        var now = _clock.Now;
        var cutoff = _policy.DeletedBefore(now);
        Guid[] expired;
        using (var read = _units.Begin(requiresNew: true, isTransactional: false))
        {
            var deleted = await _bin.DeletedAsync();
            expired = await _query.ToArrayAsync(deleted.Where(f => f.DeletionTime <= cutoff)
                .OrderBy(f => f.DeletionTime).ThenBy(f => f.Id).Take(500).Select(f => f.Id), ct);
            await read.CompleteAsync(ct);
        }
        foreach (var id in expired)
            if (!await _queue.CommitAsync(task, token => _bin.PurgeAsync(id, cutoff, token), ct, "Files")) return;

        var failed = false;
        var report = new List<object>();
        var count = 0;
        Guid? after = null;
        while (true)
        {
            StorageInstance[] instances;
            using (var read = _units.Begin(requiresNew: true, isTransactional: false))
            {
                var query = (await _instances.GetQueryableAsync()).Where(s => s.Status == "Enabled" || s.Status == "Draining");
                if (after is Guid id) query = query.Where(s => s.Id.CompareTo(id) > 0);
                instances = await _query.ToArrayAsync(query.OrderBy(s => s.Id).Take(32), ct);
                await read.CompleteAsync(ct);
            }
            if (instances.Length == 0) break;
            foreach (var instance in instances)
            {
                if (!await CleanInstanceAsync(task, instance, now, ct)) failed = true;
                try
                {
                    var (keys, next) = await _storage.InventoryAsync(instance, ct);
                    var objects = keys.Where(IsObjectKey).ToArray();
                    string[] orphans = [];
                    if (!await _queue.CommitAsync(task, async token =>
                    {
                        orphans = await _cleanup.CheckInventoryAsync(instance.Id, objects, next, token);
                    }, ct, "Inventory")) return;
                    foreach (var key in orphans)
                    {
                        count++;
                        if (report.Count < 100) report.Add(new { StorageId = instance.Id, ObjectKey = key });
                        _log.LogWarning("存储实例 {StorageId} 发现无登记对象 {ObjectKey}，已保留", instance.Id, key);
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or BusinessException)
                {
                    _log.LogWarning("存储实例 {StorageId} 无法枚举对象", instance.Id);
                    failed = true;
                }
                after = instance.Id;
            }
        }
        var result = JsonSerializer.Serialize(new { OrphanCount = count, Orphans = report });
        if (!await _queue.CommitAsync(task, token => _cleanup.PruneAsync(now, _policy, token), ct, result)) return;
        if (failed) throw new IOException("物理清理未完成。");
    }

    private static bool IsObjectKey(string key)
    {
        var parts = key.Split('/');
        return parts.Length == 4 && parts[0] == "blobs" && Guid.TryParseExact(parts[3], "N", out _) &&
            parts[1] == parts[3][..2] && parts[2] == parts[3][2..4];
    }

    private async Task<bool> CleanInstanceAsync(FileTask task, StorageInstance instance, DateTime now, CancellationToken ct)
    {
        var failed = false;
        Blob[] blobs = [];
        if (!await _queue.CommitAsync(task, async token =>
        {
            blobs = await _cleanup.ClaimBlobsAsync(instance.Id, _policy.UnreferencedBefore(now), token);
        }, ct, "Blobs"))
                throw new InvalidOperationException("清理任务已失去租约。");

        foreach (var blob in blobs)
        {
            try
            {
                await _storage.DeleteAsync(instance, blob.ObjectKey, ct);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed = true;
                continue;
            }
            if (!await _queue.CommitAsync(task, token => _cleanup.RemoveBlobAsync(blob.Id, token), ct, "Blobs"))
                throw new InvalidOperationException("清理任务已失去租约。");
        }
        UploadSession[] sessions = [];
        HashSet<Guid> protectedIds = new HashSet<Guid>();
        if (!await _queue.CommitAsync(task, async token =>
        {
            sessions = await _cleanup.ClaimSessionsAsync(instance.Id, now, _upload, token);
            if (sessions.Length != 0)
                protectedIds = await _cleanup.ProtectedSessionsAsync(sessions.Select(s => s.Id).ToArray(), token);
        }, ct, "Sessions"))
                throw new InvalidOperationException("清理任务已失去租约。");
        foreach (var session in sessions)
        {
            try
            {
                await _storage.CleanSessionAsync(instance, session, protectedIds.Contains(session.Id), ct);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BusinessException)
            {
                failed = true;
                continue;
            }
            if (!await _queue.CommitAsync(task, token => _cleanup.FinishSessionAsync(session.Id, token), ct, "Sessions"))
                throw new InvalidOperationException("清理任务已失去租约。");
        }
        return !failed;
    }

    public Task CommitAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;
}
