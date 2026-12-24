using Nexus.File.Errors;
using Nexus.File.Storage;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.File.Files;

public class PreviewAppService : ApplicationService, IPreviewAppService
{
    private readonly IRepository<BlobThumbnail, Guid> _thumbnails;
    private readonly ICurrentUser _user;
    private readonly VersionManager _manager;
    private readonly IRepository<Blob, Guid> _blobs;
    private readonly IRepository<StorageInstance, Guid> _storage;
    private readonly IFileStorageProvider _provider;
    private readonly KkRenderer _renderer;
    private readonly PreviewSources _sources;

    public PreviewAppService(ICurrentUser user, VersionManager manager, IRepository<Blob, Guid> blobs,
        IRepository<StorageInstance, Guid> storage, IFileStorageProvider provider, KkRenderer renderer, PreviewSources sources,
        IRepository<BlobThumbnail, Guid> thumbnails)
    {
        _thumbnails = thumbnails;
        _user = user;
        _manager = manager;
        _blobs = blobs;
        _storage = storage;
        _provider = provider;
        _renderer = renderer;
        _sources = sources;
    }

    private async Task<(FileVersion Version, Blob Blob)> ResolveAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var file = await _manager.RequireFileAsync(fileId, ct);
        var version = await _manager.RequireVersionAsync(file, versionId, ct);
        var blob = await _blobs.GetAsync(version.BlobId, cancellationToken: ct);
        return (version, blob);
    }

    private async Task<StorageInstance> ReadableAsync(Blob blob, CancellationToken ct)
    {
        var storage = await _storage.GetAsync(blob.StorageId, cancellationToken: ct);
        if (storage.Status == "Disabled") throw new BusinessException(UploadErrorCodes.UploadUnavailable);
        return storage;
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<IRemoteStreamContent> PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var (version, blob) = await ResolveAsync(fileId, versionId, ct);
        await ReadableAsync(blob, ct);
        return await _renderer.RenderAsync(version, blob.FileSize, ct);
    }

    [DisableAuditing]
    [UnitOfWork(isTransactional: false)]
    public virtual async Task<IRemoteStreamContent> SourceAsync(string name, string? ticket, CancellationToken ct)
    {
        var entry = _sources.Find(ticket, name) ?? throw new BusinessException(UploadErrorCodes.FileMissing);
        var (_, blob) = await ResolveAsync(entry.File, entry.Version, ct);
        var storage = await ReadableAsync(blob, ct);
        var data = await _provider.OpenReadAsync(storage, blob.ObjectKey, 0, blob.FileSize, ct);
        return new RemoteStreamContent(data, name, "application/octet-stream", blob.FileSize);
    }

    public virtual async Task<IRemoteStreamContent> ThumbnailAsync(Guid fileId, Guid versionId, string size, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var (version, blob) = await ResolveAsync(fileId, versionId, ct);
        if (!BlobThumbnail.Supports(version.Extension)) throw new BusinessException(PreviewErrorCodes.Unsupported);
        await ReadableAsync(blob, ct);
        var thumbnail = await _thumbnails.FindAsync(blob.Id, cancellationToken: ct);
        var image = size switch
        {
            "small" => thumbnail?.Small,
            "medium" => thumbnail?.Medium,
            _ => throw new BusinessException(PreviewErrorCodes.Unsupported)
        };
        if (image == null) throw new BusinessException(UploadErrorCodes.FileMissing);
        return new RemoteStreamContent(new MemoryStream(image, writable: false), null, "image/png", image.Length);
    }
}
