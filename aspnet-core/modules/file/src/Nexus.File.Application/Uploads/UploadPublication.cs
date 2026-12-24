using Nexus.File.Tags;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Nexus.File.Files;

namespace Nexus.File.Uploads;

public sealed class UploadPublication : ITransientDependency
{
    private readonly UploadPublisher _publisher;
    private readonly IClock _clock;
    private readonly UploadRetention _retention;
    private readonly IRepository<UploadRequest, Guid> _requests;
    private readonly IUnitOfWorkManager _units;
    private readonly IFileStorageProvider _provider;
    private readonly ILogger<UploadPublication> _log;
    private readonly IFileOperationContext _operations;

    public UploadPublication(IFileOperationContext operations, UploadPublisher publisher, IClock clock,
        IOptions<UploadRetention> retention, IRepository<UploadRequest, Guid> requests, IUnitOfWorkManager units,
        IFileStorageProvider provider, ILogger<UploadPublication> log)
    {
        _operations = operations;
        _publisher = publisher;
        _clock = clock;
        _retention = retention.Value;
        _requests = requests;
        _units = units;
        _provider = provider;
        _log = log;
    }

    public static void ValidateMetadata(UploadMetadataInput? input)
    {
        if (input == null || input.FileName != null && string.IsNullOrWhiteSpace(input.FileName) ||
            input.Properties is { ValueKind: not JsonValueKind.Object } ||
            (input.FileId.HasValue
                ? input.FileId == Guid.Empty || input.BaseVersion is null or < 1 ||
                  input.Tags != null || input.DirectoryId.HasValue || input.FileName != null || input.Description != null || input.Properties != null
                : input.BaseVersion.HasValue || input.VersionDescription != null))
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
    }

    public async Task<UploadResultDto> PublishAsync(StorageInstance storage, UploadSession session, CancellationToken ct)
    {
        var uploadId = session.Id;
        if (session.Result != null)
            return JsonSerializer.Deserialize<UploadResultDto>(session.Result, JsonSerializerOptions.Web)!;
        var input = JsonSerializer.Deserialize<UploadMetadataInput>(session.Metadata, JsonSerializerOptions.Web)!;
        ValidateMetadata(input);
        await _operations.SetAsync(session.CreatorId, ct);
        var (fileRecord, task, blob) = await _publisher.PublishAsync(session, TagSelection.Map(input.Tags),
            input.DirectoryId, input.FileId, input.BaseVersion, input.VersionDescription,
            input.FileName ?? session.OriginalFileName, input.Description, input.Properties?.GetRawText() ?? "{}", ct);
        var duplicate = blob.ObjectKey != session.ObjectKey;
        var result = new UploadResultDto(fileRecord.Id, fileRecord.CurrentVersionId, fileRecord.Name,
            fileRecord.CurrentVersionNumber, session.FileSize, task?.Status, task == null ? _clock.Now : fileRecord.CreationTime);
        var now = _clock.Now;
        session.SaveResult(JsonSerializer.Serialize(result, JsonSerializerOptions.Web), now, _retention);
        var request = await _requests.FindAsync(uploadId, cancellationToken: ct);
        request?.RecordResult(session, now, _retention);
        if (duplicate)
        {
            _units.Current!.OnCompleted(async () =>
            {
                try
                {
                    await _provider.DeleteAsync(storage, session.ObjectKey);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    _log.LogWarning("未能清理重复上传的对象，上传会话 {UploadId}", uploadId);
                }
            });
        }
        return result;
    }
}
