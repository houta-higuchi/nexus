using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Files;

public class VersionAppService : ApplicationService, IVersionAppService
{
    private readonly ICurrentUser _user;
    private readonly VersionManager _manager;
    private readonly IRepository<Blob, Guid> _blobs;
    private readonly IRepository<StorageInstance, Guid> _storage;
    private readonly IFileStorageProvider _provider;
    private readonly IFileOperationContext _operations;

    public VersionAppService(IFileOperationContext operations, ICurrentUser user, VersionManager manager,
        IRepository<Blob, Guid> blobs, IRepository<StorageInstance, Guid> storage, IFileStorageProvider provider)
    {
        _operations = operations;
        _user = user;
        _manager = manager;
        _blobs = blobs;
        _storage = storage;
        _provider = provider;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<VersionDto> RestoreAsync(Guid fileId, Guid versionId, RestoreVersionInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        if (input.BaseVersion < 1) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        var file = await _manager.RequireFileAsync(fileId, ct);
        var source = await _manager.RequireVersionAsync(file, versionId, ct);
        await _operations.SetAsync(_user.Id, ct, versionId);
        var restored = await _manager.AppendAsync(file, input.BaseVersion, source.BlobId,
            source.OriginalFileName, source.ContentType, source.Description, ct);
        return await DescribeAsync(file, restored, ct);
    }

    public virtual async Task<VersionDto> GetAsync(Guid fileId, Guid? versionId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var file = await _manager.RequireFileAsync(fileId, ct);
        var version = await _manager.RequireVersionAsync(file, versionId ?? file.CurrentVersionId, ct);
        return await DescribeAsync(file, version, ct);
    }

    private async Task<VersionDto> DescribeAsync(StoredFile file, FileVersion version, CancellationToken ct)
    {
        var blob = await _blobs.GetAsync(version.BlobId, cancellationToken: ct);
        return new VersionDto(file.Id, file.Name, version.Id, version.VersionNumber, blob.FileSize);
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<IRemoteStreamContent> OpenReadAsync(Guid fileId, Guid versionId, long offset, long count, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var file = await _manager.RequireFileAsync(fileId, ct);
        var version = await _manager.RequireVersionAsync(file, versionId, ct);
        var blob = await _blobs.GetAsync(version.BlobId, cancellationToken: ct);
        var storage = await _storage.GetAsync(blob.StorageId, cancellationToken: ct);
        if (storage.Status == "Disabled") throw new BusinessException(UploadErrorCodes.UploadUnavailable);
        if (offset < 0 || count < 0 || offset > blob.FileSize - count)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        var stream = await _provider.OpenReadAsync(storage, blob.ObjectKey, offset, count, ct);
        return new RemoteStreamContent(stream, file.Name, "application/octet-stream", count);
    }
}
