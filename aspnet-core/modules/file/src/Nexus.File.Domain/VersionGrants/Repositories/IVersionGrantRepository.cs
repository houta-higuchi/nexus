namespace Nexus.File.VersionGrants;

public interface IVersionGrantRepository
{
    Task<bool> ExistsAsync(Guid file, Guid version, bool write, CancellationToken ct);
    Task<List<VersionGrant>> ListAsync(Guid file, Guid version, Guid? organization, string[] purposes,
        Guid? grantId, CancellationToken ct);
    Task<Guid> GrantAsync(VersionGrant candidate, CancellationToken ct);
    Task<bool> AllowsAsync(Guid file, Guid version, GrantAssignment assignment, CancellationToken ct);
}
