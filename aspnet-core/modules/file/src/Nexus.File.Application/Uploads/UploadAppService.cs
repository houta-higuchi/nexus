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
using Volo.Abp.Uow;
using Volo.Abp.Users;
using Volo.Abp;

namespace Nexus.File.Uploads;

public class UploadAppService : ApplicationService, IUploadAppService
{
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
        IFileStorageProvider provider, UploadPublisher publisher)
    {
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

    [UnitOfWork(IsDisabled = true)]
    [DisableAuditing]
    public virtual async Task<UploadResultDto> UploadAsync(IRemoteStreamContent file, string? metadata, CancellationToken ct)
    {
        if (!_options.AllowAnonymous && !_user.IsAuthenticated) throw new AbpAuthorizationException();
        try
        {
            if (file == null || string.IsNullOrWhiteSpace(file.FileName) || file.ContentLength is null or < 0)
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            var input = JsonSerializer.Deserialize<NewFileInput>(metadata ?? "{}", JsonSerializerOptions.Web);
            if (input == null || input.FileName != null && string.IsNullOrWhiteSpace(input.FileName) ||
                input.Properties is { ValueKind: not JsonValueKind.Object })
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
            return await SaveAsync(file, input, ct);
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
            storage = await _storage.FindAsync(s => s.IsDefault && s.Status == "Enabled", cancellationToken: ct)
                ?? throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable);
            session = new UploadSession(_ids.Create(), storage.Id, file.FileName!, file.ContentType,
                file.ContentLength!.Value, JsonSerializer.Serialize(input, JsonSerializerOptions.Web));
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

        UploadResultDto result;
        bool duplicate;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: true))
        {
            session = await _sessions.GetAsync(session.Id, cancellationToken: ct);
            var (fileRecord, task, blob) = await _publisher.PublishAsync(session, digest,
                input.FileName ?? session.OriginalFileName, input.Description, input.Properties?.GetRawText() ?? "{}", ct);
            await unit.CompleteAsync(ct);
            duplicate = blob.ObjectKey != session.ObjectKey;
            result = new UploadResultDto(fileRecord.Id, fileRecord.CurrentVersionId, fileRecord.Name,
                fileRecord.CurrentVersionNumber, session.FileSize, task.Status, fileRecord.CreationTime);
        }

        // 仅在发布成功后清理本次重复写入的对象，失败时仍保留可恢复的内容。
        if (duplicate)
        {
            try
            {
                await _provider.DeleteAsync(storage, session.ObjectKey);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _log.LogWarning("未能清理重复上传的对象，上传会话 {UploadId}", session.Id);
            }
        }
        return result;
    }
}
