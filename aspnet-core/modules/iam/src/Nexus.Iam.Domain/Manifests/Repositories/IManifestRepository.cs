namespace Nexus.Iam.Manifests;

public interface IManifestRepository
{
    Task<bool> LockApplicationAsync(string application, CancellationToken ct);
    Task<List<PermissionManifest>> CurrentAsync(string application, CancellationToken ct);
    Task AddAsync(PermissionManifest manifest);
}
