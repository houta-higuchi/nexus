using Nexus.Iam.Applications;

namespace Nexus.Iam.Roles;

public interface IRoleRepository
{
    Task<Dictionary<string, HashSet<string>>> RoleFeaturesAsync(string application, string[] features, CancellationToken ct, Guid[]? allowed = null);
    Task<RoleFeatures?> FeaturesAsync(Guid roleId, string application, CancellationToken ct);
    Task<List<RowPolicy>> PoliciesAsync(string application, CancellationToken ct, string[]? names = null);
    Task AddAsync(RowPolicy policy);
    Task AddAsync(MandatoryPolicy policy);
    Task<List<MandatoryPolicy>> MandatoryAsync(string application, string module, CancellationToken ct);
    Task<bool> HasMandatoryRoleAsync(string[] names, CancellationToken ct);
    Task AddAsync(RoleFeatures features);
    Task<HashSet<string>> DirectFeaturesAsync(Guid userId, string application, CancellationToken ct);
    Task<bool> AllExistAsync(string[] requested, CancellationToken ct);
    Task<string[]> AccessNamesAsync(int offset, int count, CancellationToken ct);
    Task<bool> AllApplicationsExistAsync(string[] requested, CancellationToken ct);
    Task<(long Total, List<RoleGrants> Items)> ListAsync(int offset, int size, CancellationToken ct, Guid[]? allowed = null, bool businessOnly = false);
    Task<string[]> PermissionsAsync(Guid roleId, CancellationToken ct);
    Task<string[]> ReplaceGrantsAsync(string name, string[] desired, CancellationToken ct);
    Task<List<string>> GrantsAsync(Guid userId, string code, CancellationToken ct, bool cacheable = true);
    Task<List<BusinessApplication>> AccessibleAsync(Guid userId, int page, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid id, CancellationToken ct);
}
