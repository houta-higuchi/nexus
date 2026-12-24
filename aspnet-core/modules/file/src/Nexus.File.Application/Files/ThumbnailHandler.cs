using Nexus.File.Errors;
using Nexus.File.Storage;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Nexus.File.Files;

public sealed class ThumbnailHandler : IFileTaskHandler
{
    private readonly IUnitOfWorkManager _units;
    private readonly IRepository<Blob, Guid> _blobs;
    private readonly IRepository<StorageInstance, Guid> _storage;
    private readonly IRepository<BlobThumbnail, Guid> _thumbnails;
    private readonly IFileStorageProvider _provider;
    private readonly IThumbnailEncoder _encoder;
    private (byte[] Small, byte[] Medium)? _result;

    public ThumbnailHandler(IUnitOfWorkManager units, IRepository<Blob, Guid> blobs,
        IRepository<StorageInstance, Guid> storage, IRepository<BlobThumbnail, Guid> thumbnails,
        IFileStorageProvider provider, IThumbnailEncoder encoder)
    {
        _units = units;
        _blobs = blobs;
        _storage = storage;
        _thumbnails = thumbnails;
        _provider = provider;
        _encoder = encoder;
    }

    public FileTaskGroup GetGroup() => FileTaskGroup.Thumbnail;

    public async Task PrepareAsync(FileTask task, CancellationToken ct)
    {
        StorageInstance storage;
        Blob? blob;
        using (var unit = _units.Begin(requiresNew: true, isTransactional: false))
        {
            blob = await _blobs.FindAsync(task.FileId, cancellationToken: ct);
            if (blob == null) return;
            storage = await _storage.GetAsync(blob.StorageId, cancellationToken: ct);
            await unit.CompleteAsync(ct);
        }
        if (storage.Status == "Disabled") throw new BusinessException(UploadErrorCodes.UploadUnavailable);
        if (blob.FileSize > 32 * 1024 * 1024) throw new BusinessException(PreviewErrorCodes.TooLarge);
        await using var stream = await _provider.OpenReadAsync(storage, blob.ObjectKey, 0, blob.FileSize, ct);
        var image = new byte[blob.FileSize];
        await stream.ReadExactlyAsync(image, ct);
        _result = _encoder.Encode(image);
    }

    public async Task CommitAsync(FileTask task, CancellationToken ct)
    {
        if (_result is not { } result) return;
        var thumbnail = await _thumbnails.FindAsync(task.FileId, cancellationToken: ct);
        thumbnail?.Complete(result.Small, result.Medium);
    }
}
