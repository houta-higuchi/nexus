namespace Nexus.Iam.Manifests;

public interface IManifestRepository
{
    Task<bool> LockApplicationAsync(string application, CancellationToken ct);
    Task<long> RevisionAsync(string application, CancellationToken ct);
    Task<List<PermissionManifest>> CurrentAsync(string application, CancellationToken ct);
    Task<PermissionManifest?> PublishedAsync(string application, string module, string version, CancellationToken ct);
    Task<PermissionManifest?> AtAsync(string application, string module, long revision, CancellationToken ct);
    Task AddAsync(PermissionManifest manifest);
}
