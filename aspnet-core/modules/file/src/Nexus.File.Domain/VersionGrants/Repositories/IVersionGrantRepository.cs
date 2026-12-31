namespace Nexus.File.VersionGrants;

public interface IVersionGrantRepository
{
    Task<List<VersionChoice>> ChoicesAsync(Guid? file, GrantAssignment[] assignments, CancellationToken ct,
        Guid[]? versions = null, int offset = 0);
    Task<bool> ExistsAsync(Guid file, Guid? version, bool write, CancellationToken ct);
    Task<List<VersionGrant>> ListAsync(Guid file,
        IEnumerable<(Guid? Version, Guid? Organization, string Purpose, string Principal)> ranges,
        Guid? grantId, CancellationToken ct);
    Task<Guid> GrantAsync(VersionGrant candidate, CancellationToken ct);
    Task<List<VersionGrant>> MatchAsync(Guid file, Guid version,
        IEnumerable<(Guid Role, Guid? Organization)> assignments, string purpose, string principal, CancellationToken ct);
}
