using Nexus.File.Errors;
using Nexus.File.Storage.Disk;
using Nexus.File.Storage.S3;
using Nexus.File.Uploads;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Nexus.File.Storage.Providers;

[ExposeServices(typeof(IFileStorageProvider), typeof(IMultipartStorageProvider))]
public sealed class StorageRouter : IStorageBackend, ITransientDependency
{
    private readonly DiskFileStorageProvider _disk;
    private readonly S3StorageProvider _s3;

    public StorageRouter(DiskFileStorageProvider disk, S3StorageProvider s3)
    {
        _disk = disk;
        _s3 = s3;
    }

    private IStorageBackend For(StorageInstance storage) => storage.Provider switch
    {
        "Disk" => _disk,
        "S3" => _s3,
        _ => throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable)
    };

    public Task<Stream> OpenReadAsync(StorageInstance storage, string objectKey, long offset, long count, CancellationToken ct) =>
        For(storage).OpenReadAsync(storage, objectKey, offset, count, ct);

    public Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size, CancellationToken ct) =>
        For(storage).WriteAsync(storage, objectKey, input, size, ct);

    public Task<string?> GetVerifiedDigestAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct) =>
        For(storage).GetVerifiedDigestAsync(storage, session, parts, ct);

    public Task DeleteAsync(StorageInstance storage, string objectKey) =>
        For(storage).DeleteAsync(storage, objectKey);

    public Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
        For(storage).InitiateAsync(storage, session, ct);

    public Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
        For(storage).AbortAsync(storage, session, ct);

    public Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session, int number,
        Stream input, CancellationToken ct) =>
        For(storage).UploadPartAsync(storage, session, number, input, ct);

    public Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct) =>
        For(storage).CompleteAsync(storage, session, parts, ct);
}
