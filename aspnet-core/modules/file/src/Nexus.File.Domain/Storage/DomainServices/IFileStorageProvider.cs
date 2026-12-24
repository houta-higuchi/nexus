namespace Nexus.File.Storage;

public interface IFileStorageProvider
{
    Task<string> WriteAsync(StorageInstance storage, string objectKey, Stream input, long size, CancellationToken ct);

    Task DeleteAsync(StorageInstance storage, string objectKey);
}
