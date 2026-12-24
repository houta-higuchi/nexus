namespace Nexus.File.Storage;

public interface IStorageRepository
{
    Task LockConfigurationAsync(CancellationToken ct);
    Task<StorageInstance> DefaultAsync(CancellationToken ct);
    Task<StorageInstance> RequireWritableAsync(Guid id, CancellationToken ct);
    Task<T> WriteAsync<T>(Guid id, Guid? uploadId, bool requireEnabled, Func<StorageInstance, Task<T>> write, CancellationToken ct);
    Task EnsureIdleAsync(Guid id, CancellationToken ct);
    Task BindLocationAsync(Guid id, string location, CancellationToken ct);
}
