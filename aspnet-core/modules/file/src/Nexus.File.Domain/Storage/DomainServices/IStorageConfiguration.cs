namespace Nexus.File.Storage;

public interface IStorageConfiguration
{
    StorageInstance Create(Guid id, string? name, string? provider, string? location);
    void SetCredentials(StorageInstance storage, string? access, string? secret);
    Task TestConnectionAsync(StorageInstance storage, Guid probe, CancellationToken ct);
}
