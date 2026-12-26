namespace Nexus.File.VersionGrants;

public interface IVersionGrantRepository
{
    Task<List<VersionChoice>> ChoicesAsync(Guid? file, GrantAssignment[] assignments, CancellationToken ct,
        Guid[]? versions = null);
    Task<bool> ExistsAsync(Guid file, Guid? version, bool write, CancellationToken ct);
    Task<List<VersionGrant>> ListAsync(Guid file, Guid? version, Guid? organization, string[] purposes,
        Guid? grantId, CancellationToken ct, string? principal = null);
    Task<Guid> GrantAsync(VersionGrant candidate, CancellationToken ct);
    Task<List<VersionGrant>> MatchAsync(Guid file, Guid version, Guid role, Guid? organization,
        string purpose, string principal, CancellationToken ct);
    Task<bool> AllowsAsync(Guid file, Guid version, GrantAssignment assignment, CancellationToken ct);
}
