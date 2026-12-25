using System.Security.Claims;
using Microsoft.Extensions.Options;
using Nexus.File.Errors;
using Nexus.File.Storage;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Claims;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Nexus.File.Uploads;

public sealed class UploadMergeHandler : IFileTaskHandler
{
    private readonly IUploadSessionRepository _sessions;
    private readonly IRepository<UploadPart> _parts;
    private readonly IStorageRepository _storage;
    private readonly IMultipartStorageProvider _multipart;
    private readonly IFileStorageProvider _provider;
    private readonly UploadPublication _publication;
    private readonly FileTaskQueue _queue;
    private readonly IUnitOfWorkManager _units;
    private readonly UploadRetention _retention;
    private readonly IClock _clock;
    private readonly ICurrentPrincipalAccessor _principals;

    public UploadMergeHandler(IUploadSessionRepository sessions, IRepository<UploadPart> parts,
        IStorageRepository storage, IMultipartStorageProvider multipart, IFileStorageProvider provider,
        UploadPublication publication, FileTaskQueue queue, IUnitOfWorkManager units,
        IOptions<UploadRetention> retention, IClock clock, ICurrentPrincipalAccessor principals)
    {
        _sessions = sessions;
        _parts = parts;
        _storage = storage;
        _multipart = multipart;
        _provider = provider;
        _publication = publication;
        _queue = queue;
        _units = units;
        _retention = retention.Value;
        _clock = clock;
        _principals = principals;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.UploadMerge;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        UploadSession session;
        StorageInstance storage;
        UploadPart[] parts;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await RequireSessionAsync(task, "Merging", ct);
            storage = await _storage.RequireWritableAsync(session.StorageId, ct);
            parts = (await _parts.GetListAsync(p => p.UploadId == session.Id, cancellationToken: ct))
                .OrderBy(p => p.PartNumber).ToArray();
            await unit.CompleteAsync(ct);
        }

        // 接管时先验证已写入的对象，避免在进程退出后重复合并。
        var digest = await _provider.GetVerifiedDigestAsync(storage, session, parts, ct)
            ?? await _multipart.CompleteAsync(storage, session, parts, ct);
        if (!await _queue.CommitAsync(task, async token =>
        {
            var current = await RequireSessionAsync(task, "Merging", token);
            await _storage.RequireWritableAsync(current.StorageId, token);
            current.FinishMerge(digest);
            current.Refresh(_clock.Now, _retention);
        }, ct, "Merged"))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
    }

    public async Task CommitAsync(FileTask task, CancellationToken ct)
    {
        var session = await RequireSessionAsync(task, "Merged", ct);
        var storage = await _storage.RequireWritableAsync(session.StorageId, ct);
        using var origin = task.CreatorId is Guid id
            ? _principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, id.ToString())], "FileUpload")))
            : null;
        await _publication.PublishAsync(storage, session, ct);
    }

    public async Task FailedAsync(FileTask task, Exception error, CancellationToken ct)
    {
        if (error is BusinessException { Code: UploadErrorCodes.UploadMissing }) return;
        var session = await _sessions.LockAsync(task.TargetId, ct);
        if (session.CreatorId == task.CreatorId)
            session.FailCompletion((error as BusinessException)?.Code ?? UploadErrorCodes.UploadUnavailable);
    }

    private async Task<UploadSession> RequireSessionAsync(FileTask task, string status, CancellationToken ct)
    {
        var session = await _sessions.LockAsync(task.TargetId, ct);
        if (session.CreatorId != task.CreatorId || session.StatusAt(_clock.Now, _retention) != status)
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        return session;
    }
}
