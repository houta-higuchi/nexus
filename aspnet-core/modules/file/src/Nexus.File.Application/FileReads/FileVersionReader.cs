using Nexus.File.Files;
using Nexus.File.Storage;
using Volo.Abp.Content;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.File.FileReads;

// Only used after the application service has checked the actual version and purpose.
public sealed class FileVersionReader : ITransientDependency
{
    private readonly VersionManager manager;
    private readonly IRepository<Blob, Guid> blobs;
    private readonly IRepository<StorageInstance, Guid> storage;
    private readonly IFileStorageProvider provider;

    public FileVersionReader(VersionManager manager, IRepository<Blob, Guid> blobs,
        IRepository<StorageInstance, Guid> storage, IFileStorageProvider provider)
    {
        this.manager = manager;
        this.blobs = blobs;
        this.storage = storage;
        this.provider = provider;
    }

    public async Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var file = await manager.RequireFileAsync(fileId, ct);
        var version = await manager.RequireVersionAsync(file, versionId, ct);
        return new FileMetadataDto(file.Id, version.Id, file.Name, version.VersionNumber, version.ContentType);
    }

    public async Task<IRemoteStreamContent> OpenAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var file = await manager.RequireFileAsync(fileId, ct);
        var version = await manager.RequireVersionAsync(file, versionId, ct);
        var blob = await blobs.GetAsync(version.BlobId, cancellationToken: ct);
        var instance = await storage.GetAsync(blob.StorageId, cancellationToken: ct);
        instance.RequireReadable();
        var stream = await provider.OpenReadAsync(instance, blob.ObjectKey, 0, blob.FileSize, ct);
        return new RemoteStreamContent(stream, null, "application/octet-stream", blob.FileSize);
    }
}
