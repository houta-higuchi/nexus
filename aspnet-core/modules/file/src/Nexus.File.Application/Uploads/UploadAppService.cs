using Nexus.File.Permissions;
using Nexus.File.Tags;
using Nexus.File.Directories;
using Nexus.File.Tasks;
using System.Data.Common;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.File.Errors;
using Nexus.File.Files;
using Nexus.File.Storage;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;
using Volo.Abp;

namespace Nexus.File.Uploads;

[UnitOfWork(IsDisabled = true)]
[DisableAuditing]
public class UploadAppService : ApplicationService, IUploadAppService
{
    private readonly IStorageRepository _instances;
    private readonly FileTagManager _tags;
    private readonly IDirectoryRepository _directories;
    private readonly VersionManager _versions;
    private readonly IRepository<UploadRequest, Guid> _requests;
    private readonly UploadRetention _retention;
    private readonly IClock _clock;
    private readonly IUploadSessionRepository _locks;
    private readonly IMultipartStorageProvider _multipart;
    private readonly ICurrentUser _user;
    private readonly UploadOptions _options;
    private readonly IGuidGenerator _ids;
    private readonly IUnitOfWorkManager _units;
    private readonly IRepository<StorageInstance, Guid> _storage;
    private readonly IRepository<UploadSession, Guid> _sessions;
    private readonly IRepository<UploadPart> _parts;
    private readonly IFileStorageProvider _provider;
    private readonly UploadPublication _publication;
    private readonly IRepository<FileTask, Guid> _tasks;
    private readonly ILogger<UploadAppService> _log;

    public UploadAppService(IStorageRepository instances, ILogger<UploadAppService> log, ICurrentUser user, IOptions<UploadOptions> options,
        IGuidGenerator ids, IUnitOfWorkManager units, IRepository<StorageInstance, Guid> storage,
        IRepository<UploadSession, Guid> sessions, IRepository<UploadPart> parts,
        IFileStorageProvider provider, UploadPublication publication, IClock clock, IRepository<FileTask, Guid> tasks,
        IUploadSessionRepository locks, IMultipartStorageProvider multipart, IOptions<UploadRetention> retention,
        IRepository<UploadRequest, Guid> requests, VersionManager versions, IDirectoryRepository directories, FileTagManager tags)
    {
        _instances = instances;
        _tags = tags;
        _versions = versions;
        _directories = directories;
        _requests = requests;
        _retention = retention.Value;
        _clock = clock;
        _locks = locks;
        _multipart = multipart;
        _log = log;
        _user = user;
        _options = options.Value;
        _ids = ids;
        _units = units;
        _storage = storage;
        _sessions = sessions;
        _parts = parts;
        _provider = provider;
        _publication = publication;
        _tasks = tasks;
    }

    public virtual async Task<UploadLookupDto> CreateAsync(CreateUploadInput input, CancellationToken ct)
    {
        AuthorizeUpload();
        var size = input.RequireFileSize();
        var metadata = input.Metadata ?? new UploadMetadataInput(null, null, null);
        UploadMetadataInput.ValidateMetadata(metadata);
        RequireTarget(metadata);
        var key = RequestKey(metadata.RequestId);
        var request = JsonSerializer.SerializeToNode(new
        {
            input.OriginalFileName, input.FileSize, Sha256 = input.Sha256?.ToLowerInvariant(), Metadata = metadata
        }, JsonSerializerOptions.Web)!;
        if (input.ContentType != null) request["contentType"] = input.ContentType;
        var snapshot = request.ToJsonString();
        StorageInstance storage;
        using (var read = _units.Begin(requiresNew: true, isTransactional: true))
        {
            if (key != null && await ReplayAsync(key, snapshot, false, ct) is { } found)
                return found;
            await ValidateTargetAsync(metadata, ct);
            storage = await _instances.DefaultAsync(ct);
            await read.CompleteAsync(ct);
        }
        var session = UploadSession.Multipart(_ids.Create(), storage.Id, input.OriginalFileName,
            size, JsonSerializer.Serialize(metadata, JsonSerializerOptions.Web), input.Sha256, input.ContentType);
        await _multipart.InitiateAsync(storage, session, ct);
        var committing = false;
        try
        {
            using var unit = _units.Begin(requiresNew: true, isTransactional: true);
            if (key != null)
            {
                await _locks.LockRequestAsync(key, ct);
                if (await ReplayAsync(key, snapshot, true, ct) is { } replay) return replay;
                await _requests.InsertAsync(new UploadRequest(session.Id, key, snapshot), cancellationToken: ct);
            }
            if ((await _instances.DefaultAsync(ct)).Id != storage.Id)
                throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
            session.Refresh(_clock.Now, _retention);
            await _sessions.InsertAsync(session, cancellationToken: ct);
            committing = true;
            await unit.CompleteAsync(ct);
            return Describe(session, []);
        }
        finally
        {
            // 并发找回或创建失败时放弃未登记的远端上传。提交结果不明时保留。
            if (!committing) await AbortAsync(storage, session);
        }
    }

    public virtual async Task<UploadLookupDto> CorrectAsync(Guid uploadId, CorrectUploadInput input, CancellationToken ct)
    {
        AuthorizeUpload();
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var session = await LockOwnedAsync(uploadId, ct);
        var current = JsonSerializer.Deserialize<UploadMetadataInput>(session.Metadata, JsonSerializerOptions.Web)!;
        UploadMetadataInput updated;
        if (current.FileId.HasValue)
        {
            if (input.Tags != null || input.DirectoryId.ValueKind != JsonValueKind.Undefined ||
                input.BaseVersion is null or < 1 || input.FileName.ValueKind != JsonValueKind.Undefined ||
                input.Description.ValueKind != JsonValueKind.Undefined || input.Properties.ValueKind != JsonValueKind.Undefined)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            updated = current.WithBaseVersion(input.BaseVersion.Value);
        }
        else
        {
            if (input.BaseVersion.HasValue ||
                input.DirectoryId.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.String) ||
                input.DirectoryId.ValueKind == JsonValueKind.String && !input.DirectoryId.TryGetGuid(out _) ||
                input.FileName.ValueKind is not (JsonValueKind.String or JsonValueKind.Undefined) ||
                input.Description.ValueKind is not (JsonValueKind.String or JsonValueKind.Undefined) ||
                input.Properties.ValueKind is not (JsonValueKind.Object or JsonValueKind.Undefined) ||
                input.Tags == null && input.DirectoryId.ValueKind == JsonValueKind.Undefined && input.FileName.ValueKind == JsonValueKind.Undefined &&
                input.Description.ValueKind == JsonValueKind.Undefined && input.Properties.ValueKind == JsonValueKind.Undefined)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            updated = new UploadMetadataInput(
                input.FileName.ValueKind == JsonValueKind.String ? input.FileName.GetString() : current.FileName,
                input.Description.ValueKind == JsonValueKind.String ? input.Description.GetString() : current.Description,
                input.Properties.ValueKind == JsonValueKind.Object ? input.Properties : current.Properties,
                current.RequestId)
            {
                DirectoryId = input.DirectoryId.ValueKind switch
                {
                    JsonValueKind.Undefined => current.DirectoryId,
                    JsonValueKind.Null => null,
                    _ => input.DirectoryId.GetGuid()
                }
            }.WithTags(input.Tags ?? current.Tags);
        }
        UploadMetadataInput.ValidateMetadata(updated);
        await ValidateTargetAsync(updated, ct);
        session.CorrectMetadata(JsonSerializer.Serialize(updated, JsonSerializerOptions.Web), _clock.Now, _retention);
        var parts = await OrderedPartsAsync(uploadId, ct);
        await unit.CompleteAsync(ct);
        return Describe(session, parts);
    }

    private string? RequestKey(string? requestId)
    {
        if (requestId == null) return null;
        if (string.IsNullOrWhiteSpace(requestId)) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        var scope = !_user.IsAuthenticated ? "test" : $"{_user.TenantId}:{_user.Id}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{scope}:{requestId}")));
    }

    public virtual async Task<UploadLookupDto> FindAsync(string requestId, CancellationToken ct)
    {
        AuthorizeUpload();
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var found = await ReplayAsync(RequestKey(requestId)!, null, false, ct)
            ?? throw new BusinessException(UploadErrorCodes.UploadMissing);
        await unit.CompleteAsync(ct);
        return found;
    }

    private async Task<UploadLookupDto?> ReplayAsync(string key, string? snapshot, bool replaceExpired,
        CancellationToken ct)
    {
        var request = await _requests.FindAsync(r => r.Key == key, cancellationToken: ct);
        if (request == null) return null;

        UploadLookupDto? result = null;
        if (request.ResultAt(_clock.Now) is { } saved)
            result = JsonSerializer.Deserialize<UploadResultDto>(saved, JsonSerializerOptions.Web);
        else if (request.Result == null)
        {
            try
            {
                var session = await LockOwnedAsync(request.Id, ct);
                result = await DescribeProgressAsync(session, ct);
            }
            catch (BusinessException error) when (error.Code == UploadErrorCodes.UploadMissing)
            {
                // 未完成会话与取消、过期记录到达保留期限后，可重新使用标识。
            }
        }
        if (result == null && replaceExpired)
            await _requests.DeleteAsync(request, autoSave: true, cancellationToken: ct);
        if (result != null && snapshot != null &&
            !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(request.Snapshot),
                JsonSerializer.Deserialize<JsonElement>(snapshot)))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        return result;
    }

    public virtual async Task<UploadLookupDto> GetAsync(Guid uploadId, CancellationToken ct)
    {
        AuthorizeUpload();
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var session = await LockOwnedAsync(uploadId, ct);
        var result = await DescribeProgressAsync(session, ct);
        await unit.CompleteAsync(ct);
        return result;
    }

    private async Task<UploadLookupDto> DescribeProgressAsync(UploadSession session, CancellationToken ct)
    {
        var parts = await OrderedPartsAsync(session.Id, ct);
        var interrupted = session.StatusAt(_clock.Now, _retention) == "Merging" &&
            !session.HasMergeLease(_clock.Now) && !await HasMergeTaskAsync(session.Id, ct);
        return Describe(session, parts, interrupted: interrupted);
    }

    private Task<bool> HasMergeTaskAsync(Guid uploadId, CancellationToken ct) =>
        _tasks.AnyAsync(t => t.Type == nameof(FileTaskGroup.UploadMerge) && t.TargetId == uploadId &&
            (t.Status == "Pending" || t.Status == "Running"), ct);

    public virtual async Task UploadPartAsync(Guid uploadId, int partNumber, IRemoteStreamContent content,
        CancellationToken ct)
    {
        AuthorizeUpload();
        StorageInstance storage;
        UploadSession session;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: false))
        {
            session = await _sessions.FindAsync(uploadId, cancellationToken: ct)
                ?? throw new BusinessException(UploadErrorCodes.UploadMissing);
            RequireOwner(session);
            RequireCurrent(session);
            var size = session.RequirePart(partNumber);
            if (content.ContentLength is long length && length != size)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            storage = await _instances.RequireWritableAsync(session.StorageId, ct);
            await unit.CompleteAsync(ct);
        }

        var candidate = await _multipart.UploadPartAsync(storage, session, partNumber, content.GetStream(), ct);
        UploadPart? existing;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await LockOwnedAsync(uploadId, ct);
            RequireCurrent(session);
            await _instances.RequireWritableAsync(session.StorageId, ct);
            session.RequirePart(partNumber);
            existing = await _parts.FindAsync(p => p.UploadId == uploadId && p.PartNumber == partNumber,
                cancellationToken: ct);
            if (existing == null)
            {
                var count = await _parts.CountAsync(p => p.UploadId == uploadId, ct);
                session.RecordPart(candidate, count, _clock.Now, _retention);
                await _parts.InsertAsync(candidate, cancellationToken: ct);
            }
            await unit.CompleteAsync(ct);
        }

        // 提交结果不明时保留候选对象。只有确定未被引用才可删除。
        if (existing != null)
        {
            await DeleteDuplicateAsync(storage, uploadId, candidate.ObjectKey!);
            existing.VerifyReplay(candidate);
        }
    }

    public virtual async Task CancelAsync(Guid uploadId, CancellationToken ct)
    {
        AuthorizeUpload();
        UploadSession session;
        StorageInstance storage;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await LockOwnedAsync(uploadId, ct);
            session.Cancel(_clock.Now, _retention);
            storage = await _storage.GetAsync(session.StorageId, cancellationToken: ct);
            await unit.CompleteAsync(ct);
        }
        await AbortAsync(storage, session);
    }

    private async Task AbortAsync(StorageInstance storage, UploadSession session)
    {
        try
        {
            storage.RequireWritable();
            await _multipart.AbortAsync(storage, session, CancellationToken.None);
        }
        catch (BusinessException)
        {
            _log.LogWarning("未能中止存储端上传，会话 {UploadId}", session.Id);
        }
    }

    public virtual async Task<UploadLookupDto> CompleteAsync(Guid uploadId, CancellationToken ct)
    {
        AuthorizeUpload();
        try
        {
            return await CompleteCoreAsync(uploadId, ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error.GetBaseException() is DbException { IsTransient: true })
        {
            throw new BusinessException(UploadErrorCodes.UploadUnavailable, innerException: error);
        }
    }

    private async Task<UploadLookupDto> CompleteCoreAsync(Guid uploadId, CancellationToken ct, Stream? ordinary = null)
    {
        StorageInstance storage;
        UploadSession session;
        UploadPart[] parts;
        bool recovering;
        Guid? lease = null;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await LockOwnedAsync(uploadId, ct);
            RequireCurrent(session);
            if (session.Status == "Completed") return Describe(session, []);
            recovering = session.Status is "Merging" or "Merged" || session.MultipartSize == null;
            storage = await _instances.RequireWritableAsync(session.StorageId, ct);
            parts = await OrderedPartsAsync(uploadId, ct);
            if (session.MultipartSize != null && session.Status is "Merging" or "Merged" &&
                await HasMergeTaskAsync(uploadId, ct))
                return Describe(session, parts, "Merging");

            if (session.HasMergeLease(_clock.Now)) return Describe(session, parts);
            if (!recovering) session.BeginMerge(parts, _clock.Now, _retention);
            if (_options.AsyncCompletion && session.MultipartSize != null && session.Status == "Merging")
            {
                await _tasks.InsertAsync(new FileTask(_ids.Create(), uploadId, FileTaskGroup.UploadMerge),
                    cancellationToken: ct);
                await unit.CompleteAsync(ct);
                return Describe(session, parts);
            }
            if (session.Status == "Merging")
            {
                lease = _ids.Create();
                session.ClaimMerge(lease.Value, _clock.Now);
            }
            await unit.CompleteAsync(ct);
        }

        try
        {
            string digest;
            if (lease.HasValue)
            {
                var verified = recovering ? await _provider.GetVerifiedDigestAsync(storage, session, parts, ct) : null;
                digest = verified ?? await _multipart.CompleteAsync(storage, session, parts, ct);
            }
            else
            {
                var verified = await _provider.GetVerifiedDigestAsync(storage, session, parts, ct);
                if (verified == null && ordinary != null && session.Status == "Uploading")
                {
                    try
                    {
                        verified = await _provider.WriteAsync(storage, session.ObjectKey, ordinary, session.FileSize, ct);
                    }
                    catch (BusinessException error) when (error.Code == UploadErrorCodes.DefaultStorageUnavailable &&
                        session.ExpectedSha256 != null)
                    {
                        // 并发重放可能已经原子写入相同目标。只有内容核实通过才能继续。
                        verified = await _provider.GetVerifiedDigestAsync(storage, session, parts, ct);
                        if (verified == null) throw;
                    }
                }
                digest = verified ?? throw new BusinessException(UploadErrorCodes.InvalidUpload);
            }

            using var unit = _units.Begin(requiresNew: true, isTransactional: true);
            session = await LockOwnedAsync(uploadId, ct);
            RequireCurrent(session);
            if (session.Status == "Completed") return Describe(session, []);
            if (lease.HasValue && !session.ReleaseMerge(lease.Value, _clock.Now))
                throw new BusinessException(UploadErrorCodes.UploadConflict);
            await _instances.RequireWritableAsync(session.StorageId, ct);
            if (session.Status != "Merged") session.Refresh(_clock.Now, _retention);
            if (session.Status == "Uploading")
                await _parts.InsertAsync(session.RecordContent(digest), cancellationToken: ct);
            else if (session.Status == "Merging")
                session.FinishMerge(digest);
            await unit.CompleteAsync(ct);
        }
        catch (Exception error) when (lease.HasValue)
        {
            // 登记提交中断保留 Merging，下一执行者先核实完整对象。失租者不能撤销新租约。
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var recovery = _units.Begin(requiresNew: true, isTransactional: true);
            var failed = await LockOwnedAsync(uploadId, timeout.Token);
            if (failed.ReleaseMerge(lease.Value, _clock.Now) && !recovering &&
                error is BusinessException or OperationCanceledException)
                failed.AbortMerge();
            await recovery.CompleteAsync(timeout.Token);
            throw;
        }
        try
        {
            return await PublishAsync(storage, uploadId, ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error.GetBaseException() is DbException { IsTransient: true })
        {
            // 发布事务回滚后才单独续期。版本、目录等业务冲突不延长已合并会话的寿命。
            using var recovery = _units.Begin(requiresNew: true, isTransactional: true);
            var failed = await LockOwnedAsync(uploadId, ct);
            if (failed.Status == "Merged" && failed.StatusAt(_clock.Now, _retention) == "Merged")
                failed.Refresh(_clock.Now, _retention);
            await recovery.CompleteAsync(ct);
            throw;
        }
    }

    private async Task<UploadPart[]> OrderedPartsAsync(Guid uploadId, CancellationToken ct)
    {
        var parts = await _parts.GetListAsync(p => p.UploadId == uploadId, cancellationToken: ct);
        return parts.OrderBy(p => p.PartNumber).ToArray();
    }

    private UploadLookupDto Describe(UploadSession session, UploadPart[] parts, string? processing = null, bool interrupted = false)
    {
        var status = session.StatusAt(_clock.Now, _retention);
        if (session.Result != null)
            return JsonSerializer.Deserialize<UploadResultDto>(session.Result, JsonSerializerOptions.Web)!;

        var ranges = new List<PartRangeDto>();
        for (var i = 0; i < parts.Length; i++)
        {
            var start = parts[i].PartNumber;
            while (i + 1 < parts.Length && parts[i + 1].PartNumber == parts[i].PartNumber + 1) i++;
            ranges.Add(new PartRangeDto(start, parts[i].PartNumber));
        }
        return new UploadSessionDto(session.Id, processing ?? status, session.PartSize, ranges.ToArray(),
            session.ExpiresAt ?? session.CreationTime.AddHours(_retention.IdleHours), interrupted ? UploadErrorCodes.UploadUnavailable : session.GetCompletionError());
    }

    private async Task<UploadSession> LockOwnedAsync(Guid uploadId, CancellationToken ct)
    {
        var session = await _locks.LockAsync(uploadId, ct);
        RequireOwner(session);
        return session;
    }

    private void RequireOwner(UploadSession session)
    {
        if (session.CreatorId != _user.Id) throw new BusinessException(UploadErrorCodes.UploadMissing);
        if (_options.NewFilesOnly)
            RequireTarget(JsonSerializer.Deserialize<UploadMetadataInput>(session.Metadata, JsonSerializerOptions.Web)!);
    }

    private void RequireTarget(UploadMetadataInput input)
    {
        if (_options.NewFilesOnly && (input.FileId != null || input.DirectoryId != null || input.Tags != null))
            throw new BusinessException(FileAccessErrorCodes.ScopeDenied);
    }

    private void RequireCurrent(UploadSession session)
    {
        if (session.StatusAt(_clock.Now, _retention) is "Cancelled" or "Expired")
            throw new BusinessException(UploadErrorCodes.UploadConflict);
    }

    private void AuthorizeUpload()
    {
        if (_user.IsAuthenticated || !_options.AllowAnonymous) _user.RequireFileAccess();
    }

    private async Task ValidateTargetAsync(UploadMetadataInput input, CancellationToken ct)
    {
        RequireTarget(input);
        await _tags.ValidateAsync(TagSelection.Map(input.Tags), ct);
        if (input.DirectoryId is Guid directoryId) await _directories.RequireWritableAsync(directoryId, ct);
        if (input.FileId is Guid fileId)
            (await _versions.RequireFileAsync(fileId, ct)).RequireBaseVersion(input.BaseVersion!.Value);
    }

    public virtual async Task<UploadResultDto> UploadAsync(IRemoteStreamContent file, string? metadata, CancellationToken ct)
    {
        AuthorizeUpload();
        try
        {
            if (file == null || string.IsNullOrWhiteSpace(file.FileName) || file.ContentLength is null or < 0 or > UploadLimits.MaxFileSize)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            var input = JsonSerializer.Deserialize<UploadMetadataInput>(metadata ?? "{}", JsonSerializerOptions.Web);
            UploadMetadataInput.ValidateMetadata(input);
            RequireTarget(input!);
            return await SaveAsync(file, input!, ct);
        }
        catch (JsonException error)
        {
            throw new BusinessException(UploadErrorCodes.InvalidUpload, innerException: error);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error.GetBaseException() is DbException { IsTransient: true })
        {
            throw new BusinessException(UploadErrorCodes.UploadUnavailable, innerException: error);
        }
    }

    private async Task<UploadResultDto> SaveAsync(IRemoteStreamContent file, UploadMetadataInput input, CancellationToken ct)
    {
        var key = RequestKey(input.RequestId);
        var stream = file.GetStream();
        string? sha256 = null;
        if (key != null)
        {
            // HTTP 表单已经按阈值缓冲。首次登记前绑定完整内容，包括大小相同的不同文件。
            var offset = stream.Position;
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            stream.Position = offset;
        }
        Guid uploadId;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            var snapshot = JsonSerializer.Serialize(new
            {
                file.FileName, file.ContentType, file.ContentLength, Sha256 = sha256, Metadata = input
            }, JsonSerializerOptions.Web);
            UploadLookupDto? replay = null;
            if (key != null)
            {
                await _locks.LockRequestAsync(key, ct);
                replay = await ReplayAsync(key, snapshot, true, ct);
            }
            if (replay is UploadResultDto completed) return completed;
            if (replay is UploadSessionDto prior)
            {
                uploadId = prior.UploadId;
            }
            else
            {
                await ValidateTargetAsync(input, ct);
                var storage = await _instances.DefaultAsync(ct);
                var session = new UploadSession(_ids.Create(), storage.Id, file.FileName!, file.ContentType,
                    file.ContentLength!.Value, JsonSerializer.Serialize(input, JsonSerializerOptions.Web), sha256);
                uploadId = session.Id;
                session.Refresh(_clock.Now, _retention);
                await _sessions.InsertAsync(session, cancellationToken: ct);
                if (key != null)
                    await _requests.InsertAsync(new UploadRequest(session.Id, key, snapshot), cancellationToken: ct);
            }
            await unit.CompleteAsync(ct);
        }

        return (UploadResultDto)await CompleteCoreAsync(uploadId, ct, stream);
    }

    private async Task<UploadResultDto> PublishAsync(StorageInstance storage, Guid uploadId, CancellationToken ct)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var session = await LockOwnedAsync(uploadId, ct);
        RequireCurrent(session);
        storage = await _instances.RequireWritableAsync(session.StorageId, ct);
        var result = await _publication.PublishAsync(storage, session, ct);
        await unit.CompleteAsync(ct);
        return result;
    }

    private async Task DeleteDuplicateAsync(StorageInstance storage, Guid uploadId, string key)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _provider.DeleteAsync(storage, key, timeout.Token);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            _log.LogWarning("未能清理重复上传的对象，上传会话 {UploadId}", uploadId);
        }
    }
}
