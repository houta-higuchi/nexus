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

    public CleanupHandler(IRecycleRepository bin, IAsyncQueryableExecuter query,
        IOptions<UploadRetention> upload,
        ICleanupRepository cleanup, FileTaskQueue queue, IUnitOfWorkManager units,
        IOptions<FileRetention> policy, IClock clock, IRepository<StorageInstance, Guid> instances, IFileStorageProvider storage)
    {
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

        Blob[] blobs = [];
        if (!await _queue.CommitAsync(task, async token =>
        {
            blobs = await _cleanup.ClaimBlobsAsync(_policy.UnreferencedBefore(now), token);
        }, ct, "Blobs")) return;

        var failed = false;
        foreach (var blob in blobs)
        {
            var instance = await _instances.GetAsync(blob.StorageId, cancellationToken: ct);
            try
            {
                await _storage.DeleteAsync(instance, blob.ObjectKey);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed = true;
                continue;
            }
            if (!await _queue.CommitAsync(task, token => _cleanup.RemoveBlobAsync(blob.Id, token), ct, "Blobs")) return;
        }
        UploadSession[] sessions = [];
        HashSet<Guid> protectedIds = new HashSet<Guid>();
        if (!await _queue.CommitAsync(task, async token =>
        {
            sessions = await _cleanup.ClaimSessionsAsync(now, _upload, token);
            if (sessions.Length != 0)
                protectedIds = await _cleanup.ProtectedSessionsAsync(sessions.Select(s => s.Id).ToArray(), token);
        }, ct, "Sessions")) return;
        foreach (var session in sessions)
        {
            var instance = await _instances.GetAsync(session.StorageId, cancellationToken: ct);
            try
            {
                await _storage.CleanSessionAsync(instance, session, protectedIds.Contains(session.Id), ct);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BusinessException)
            {
                failed = true;
                continue;
            }
            if (!await _queue.CommitAsync(task, token => _cleanup.FinishSessionAsync(session.Id, token), ct, "Sessions")) return;
        }
        if (!await _queue.CommitAsync(task, token => _cleanup.PruneAsync(now, _policy, token), ct, "Retention")) return;
        if (failed) throw new IOException("物理清理未完成。");
    }

    public Task CommitAsync(FileTask task, CancellationToken ct) => Task.CompletedTask;
}
