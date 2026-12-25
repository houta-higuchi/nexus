using Volo.Abp.Uow;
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
    private readonly IUnitOfWorkManager _units;
    private readonly IStorageRepository _instances;
    private readonly DiskFileStorageProvider _disk;
    private readonly S3StorageProvider _s3;

    public StorageRouter(DiskFileStorageProvider disk, S3StorageProvider s3,
        IStorageRepository instances, IUnitOfWorkManager units)
    {
        _units = units;
        _instances = instances;
        _disk = disk;
        _s3 = s3;
    }

    private IStorageBackend For(StorageInstance storage) => storage.Provider switch
    {
        "Disk" => _disk,
        "S3" => _s3,
        _ => throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable)
    };

    private async Task<T> GuardAsync<T>(StorageInstance storage, Func<StorageInstance, Task<T>> write,
        CancellationToken ct, bool requireEnabled = false, Guid? uploadId = null)
    {
        using var unit = _units.Begin(requiresNew: true, isTransactional: false);
        if (storage.BoundLocation == null)
        {
            var location = storage.Provider == "Disk" ? _disk.GetRoot(storage) : _s3.GetLocation(storage);
            await _instances.BindLocationAsync(storage.Id, location, ct);
        }
        var result = await _instances.WriteAsync(storage.Id, uploadId, requireEnabled, write, ct);
        await unit.CompleteAsync(ct);
        return result;
    }

    public Task<(string[] Keys, string? Next)> InventoryAsync(StorageInstance storage, CancellationToken ct) =>
        For(storage).InventoryAsync(storage, ct);

    public Task<Stream> OpenReadAsync(StorageInstance storage, string objectKey, long offset, long count, CancellationToken ct) =>
        For(storage).OpenReadAsync(storage, objectKey, offset, count, ct);

    public Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size, CancellationToken ct) =>
        GuardAsync(storage, s => For(s).WriteAsync(s, objectKey, input, size, ct), ct,
            uploadId: Guid.TryParseExact(Path.GetFileName(objectKey), "N", out var id) ? id : null);

    public Task<string?> GetVerifiedDigestAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct) =>
        For(storage).GetVerifiedDigestAsync(storage, session, parts, ct);

    public Task CleanSessionAsync(StorageInstance storage, UploadSession session, bool keepObject, CancellationToken ct) =>
        GuardAsync(storage, async s =>
        {
            await For(s).CleanSessionAsync(s, session, keepObject, ct);
            return true;
        }, ct);

    public async Task DeleteAsync(StorageInstance storage, string objectKey, CancellationToken ct)
    {
        try
        {
            await GuardAsync(storage, async s =>
            {
                await For(s).DeleteAsync(s, objectKey, ct);
                return true;
            }, ct);
        }
        catch (BusinessException)
        {
            throw new IOException("Storage unavailable.");
        }
    }

    public Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
        GuardAsync(storage, async s =>
        {
            await For(s).InitiateAsync(s, session, ct);
            return true;
        }, ct, requireEnabled: true);

    public Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
        GuardAsync(storage, async s =>
        {
            await For(s).AbortAsync(s, session, ct);
            return true;
        }, ct);

    public Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session, int number,
        Stream input, CancellationToken ct) =>
        GuardAsync(storage, s => For(s).UploadPartAsync(s, session, number, input, ct), ct, uploadId: session.Id);

    public Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct) =>
        GuardAsync(storage, s => For(s).CompleteAsync(s, session, parts, ct), ct, uploadId: session.Id);
}
