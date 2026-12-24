using System.Data.Common;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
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
    private readonly UploadPublisher _publisher;
    private readonly ILogger<UploadAppService> _log;

    public UploadAppService(ILogger<UploadAppService> log, ICurrentUser user, IOptions<UploadOptions> options,
        IGuidGenerator ids, IUnitOfWorkManager units, IRepository<StorageInstance, Guid> storage,
        IRepository<UploadSession, Guid> sessions, IRepository<UploadPart> parts,
        IFileStorageProvider provider, UploadPublisher publisher, IClock clock,
        IUploadSessionRepository locks, IMultipartStorageProvider multipart)
    {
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
        _publisher = publisher;
    }

    public virtual async Task<UploadLookupDto> CreateAsync(CreateUploadInput input, CancellationToken ct)
    {
        AuthorizeUpload();
        if (string.IsNullOrWhiteSpace(input.OriginalFileName) || input.FileSize == null ||
            input.Sha256 != null && (input.Sha256.Length != 64 || !input.Sha256.All(char.IsAsciiHexDigit)))
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        var metadata = input.Metadata ?? new NewFileInput(null, null, null);
        ValidateMetadata(metadata);
        StorageInstance storage;
        using (var read = _units.Begin(requiresNew: true, isTransactional: false))
        {
            storage = await DefaultStorageAsync(ct);
            await read.CompleteAsync(ct);
        }
        var session = UploadSession.Multipart(_ids.Create(), storage.Id, input.OriginalFileName,
            input.FileSize.Value, JsonSerializer.Serialize(metadata, JsonSerializerOptions.Web), input.Sha256);
        await _multipart.InitiateAsync(storage, session, ct);
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        if ((await DefaultStorageAsync(ct)).Id != storage.Id)
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
        session.Refresh(_clock.Now);
        await _sessions.InsertAsync(session, cancellationToken: ct);
        await unit.CompleteAsync(ct);
        return Describe(session, []);
    }

    public virtual async Task<UploadLookupDto> GetAsync(Guid uploadId, CancellationToken ct)
    {
        AuthorizeUpload();
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var session = await _locks.LockAsync(uploadId, ct);
        var parts = await OrderedPartsAsync(uploadId, ct);
        await unit.CompleteAsync(ct);
        return Describe(session, parts);
    }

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
            var size = session.RequirePart(partNumber);
            if (content.ContentLength is long length && length != size)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            storage = await _storage.GetAsync(session.StorageId, cancellationToken: ct);
            await unit.CompleteAsync(ct);
        }

        var candidate = await _multipart.UploadPartAsync(storage, session, partNumber, content.GetStream(), ct);
        UploadPart? existing;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await _locks.LockAsync(uploadId, ct);
            session.RequirePart(partNumber);
            existing = await _parts.FindAsync(p => p.UploadId == uploadId && p.PartNumber == partNumber,
                cancellationToken: ct);
            if (existing == null)
            {
                var count = await _parts.CountAsync(p => p.UploadId == uploadId, ct);
                session.RecordPart(candidate, count, _clock.Now);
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
        using var unit = _units.Begin(requiresNew: true, isTransactional: true);
        var session = await _locks.LockAsync(uploadId, ct);
        session.Cancel();
        await unit.CompleteAsync(ct);
    }

    public virtual async Task<UploadLookupDto> CompleteAsync(Guid uploadId, CancellationToken ct)
    {
        AuthorizeUpload();
        StorageInstance storage;
        UploadSession session;
        UploadPart[] parts;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await _locks.LockAsync(uploadId, ct);
            if (session.Status is "Completed" or "Merging")
                return Describe(session, await OrderedPartsAsync(uploadId, ct));
            storage = await _storage.GetAsync(session.StorageId, cancellationToken: ct);
            parts = await OrderedPartsAsync(uploadId, ct);
            if (session.Status != "Merged") session.BeginMerge(parts, _clock.Now);
            await unit.CompleteAsync(ct);
        }

        if (session.Status == "Merging")
        {
            string digest;
            try
            {
                digest = await _multipart.CompleteAsync(storage, session, parts, ct);
            }
            catch (Exception error) when (error is BusinessException or OperationCanceledException)
            {
                // 传输中断时仍需撤销合并状态，不能沿用已取消的请求令牌。
                using var recovery = _units.Begin(requiresNew: true, isTransactional: true);
                var failed = await _locks.LockAsync(uploadId, CancellationToken.None);
                failed.AbortMerge();
                await recovery.CompleteAsync(CancellationToken.None);
                throw;
            }
            using var unit = _units.Begin(requiresNew: true, isTransactional: true);
            session = await _locks.LockAsync(uploadId, ct);
            session.FinishMerge(digest);
            await unit.CompleteAsync(ct);
        }
        return await PublishAsync(storage, uploadId, ct);
    }

    private async Task<UploadPart[]> OrderedPartsAsync(Guid uploadId, CancellationToken ct)
    {
        var parts = await _parts.GetListAsync(p => p.UploadId == uploadId, cancellationToken: ct);
        return parts.OrderBy(p => p.PartNumber).ToArray();
    }

    private static UploadLookupDto Describe(UploadSession session, UploadPart[] parts)
    {
        if (session.Result != null)
            return JsonSerializer.Deserialize<UploadResultDto>(session.Result, JsonSerializerOptions.Web)!;

        var ranges = new List<PartRangeDto>();
        for (var i = 0; i < parts.Length; i++)
        {
            var start = parts[i].PartNumber;
            while (i + 1 < parts.Length && parts[i + 1].PartNumber == parts[i].PartNumber + 1) i++;
            ranges.Add(new PartRangeDto(start, parts[i].PartNumber));
        }
        return new UploadSessionDto(session.Id, session.Status, session.PartSize, ranges.ToArray(),
            session.ExpiresAt ?? session.CreationTime.AddHours(24));
    }

    private void AuthorizeUpload()
    {
        if (!_options.AllowAnonymous && !_user.IsAuthenticated) throw new AbpAuthorizationException();
    }

    private async Task<StorageInstance> DefaultStorageAsync(CancellationToken ct) =>
        await _storage.FindAsync(s => s.IsDefault && s.Status == "Enabled", cancellationToken: ct)
            ?? throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);

    private static void ValidateMetadata(NewFileInput? input)
    {
        if (input == null || input.FileName != null && string.IsNullOrWhiteSpace(input.FileName) ||
            input.Properties is { ValueKind: not JsonValueKind.Object })
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
    }

    public virtual async Task<UploadResultDto> UploadAsync(IRemoteStreamContent file, string? metadata, CancellationToken ct)
    {
        AuthorizeUpload();
        try
        {
            if (file == null || string.IsNullOrWhiteSpace(file.FileName) || file.ContentLength is null or < 0)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            var input = JsonSerializer.Deserialize<NewFileInput>(metadata ?? "{}", JsonSerializerOptions.Web);
            ValidateMetadata(input);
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

    private async Task<UploadResultDto> SaveAsync(IRemoteStreamContent file, NewFileInput input, CancellationToken ct)
    {
        StorageInstance storage;
        UploadSession session;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            storage = await DefaultStorageAsync(ct);
            session = new UploadSession(_ids.Create(), storage.Id, file.FileName!, file.ContentType,
                file.ContentLength!.Value, JsonSerializer.Serialize(input, JsonSerializerOptions.Web));
            session.Refresh(_clock.Now);
            await _sessions.InsertAsync(session, cancellationToken: ct);
            await unit.CompleteAsync(ct);
        }

        var digest = await _provider.WriteAsync(storage, session.ObjectKey, file.GetStream(), session.FileSize, ct);
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await _sessions.GetAsync(session.Id, cancellationToken: ct);
            await _parts.InsertAsync(session.RecordContent(digest), cancellationToken: ct);
            await unit.CompleteAsync(ct);
        }

        return await PublishAsync(storage, session.Id, ct);
    }

    private async Task<UploadResultDto> PublishAsync(StorageInstance storage, Guid uploadId, CancellationToken ct)
    {
        UploadSession session;
        UploadResultDto result;
        bool duplicate;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await _locks.LockAsync(uploadId, ct);
            if (session.Result != null)
                return JsonSerializer.Deserialize<UploadResultDto>(session.Result, JsonSerializerOptions.Web)!;
            var input = JsonSerializer.Deserialize<NewFileInput>(session.Metadata, JsonSerializerOptions.Web)!;
            var (fileRecord, task, blob) = await _publisher.PublishAsync(session, session.MergedSha256!,
                input.FileName ?? session.OriginalFileName, input.Description, input.Properties?.GetRawText() ?? "{}", ct);
            duplicate = blob.ObjectKey != session.ObjectKey;
            result = new UploadResultDto(fileRecord.Id, fileRecord.CurrentVersionId, fileRecord.Name,
                fileRecord.CurrentVersionNumber, session.FileSize, task.Status, fileRecord.CreationTime);
            session.SaveResult(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
            await unit.CompleteAsync(ct);
        }

        // 仅在发布成功后清理本次重复写入的对象，失败时仍保留可恢复的内容。
        if (duplicate) await DeleteDuplicateAsync(storage, session.Id, session.ObjectKey);
        return result;
    }

    private async Task DeleteDuplicateAsync(StorageInstance storage, Guid uploadId, string key)
    {
        try
        {
            await _provider.DeleteAsync(storage, key);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("未能清理重复上传的对象，上传会话 {UploadId}", uploadId);
        }
    }
}
