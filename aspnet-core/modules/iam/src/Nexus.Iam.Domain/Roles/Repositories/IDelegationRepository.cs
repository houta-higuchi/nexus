namespace Nexus.Iam.Roles;

public interface IDelegationRepository
{
    Task<AdminDelegation?> FindAsync(Guid managerId, CancellationToken ct);
    Task<bool> IsPlatformAsync(Guid userId, CancellationToken ct);
    Task<List<RowPolicy>> PoliciesAsync(int offset, int size, CancellationToken ct);
    Task<bool> IsBusinessRoleAsync(Guid roleId, CancellationToken ct);
    Task<bool> HasRolesAsync(Guid userId, string[] roles, CancellationToken ct);
    Task SaveAsync(AdminDelegation scope, CancellationToken ct);
}
