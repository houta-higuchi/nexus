namespace Nexus.Iam.Roles;

public interface IDelegationRepository
{
    Task<AdminDelegation?> FindAsync(Guid managerId, CancellationToken ct);
    Task<bool> IsPlatformAsync(Guid userId, CancellationToken ct);
    Task<(long Total, List<RowPolicy> Items)> PoliciesAsync(int offset, int size, CancellationToken ct);
    Task<bool> IsBusinessRoleAsync(Guid roleId, CancellationToken ct);
    Task<List<RoleFeatures>> FeaturesAsync(string application, Guid[] roles, CancellationToken ct);
    Task<bool> HasOtherRolesAsync(string application, string[] features, Guid[] allowed, CancellationToken ct);
    Task<Guid[]> PolicyRolesAsync(string application, string scope, int offset, int size, CancellationToken ct);
    Task<Guid[]> BeneficiaryRolesAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
    Task<bool> HasRolesAsync(Guid userId, string[] roles, CancellationToken ct);
    Task SaveAsync(AdminDelegation scope, CancellationToken ct);
}
