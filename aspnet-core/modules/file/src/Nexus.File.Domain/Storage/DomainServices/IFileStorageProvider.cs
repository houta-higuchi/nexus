using Nexus.File.Uploads;

namespace Nexus.File.Storage;

public interface IFileStorageProvider
{
    Task<Stream> OpenReadAsync(StorageInstance storage, string objectKey, long offset, long count, CancellationToken ct);

    Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size, CancellationToken ct);

    Task<string?> GetVerifiedDigestAsync(StorageInstance storage, UploadSession session,
        IReadOnlyList<UploadPart> parts, CancellationToken ct);

    Task CleanSessionAsync(StorageInstance storage, UploadSession session, bool keepObject, CancellationToken ct);

    Task<(string[] Keys, string? Next)> InventoryAsync(StorageInstance storage, CancellationToken ct);

    Task DeleteAsync(StorageInstance storage, string objectKey, CancellationToken ct);
}
