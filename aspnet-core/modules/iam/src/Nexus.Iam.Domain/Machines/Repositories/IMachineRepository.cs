using Nexus.Iam.Roles;

namespace Nexus.Iam.Machines;

public interface IMachineRepository
{
    Task AddAsync(MachineIdentity identity);
    Task<MachineIdentity?> FindAsync(Guid id, CancellationToken ct);
    Task<MachineIdentity?> ByClientAsync(string clientId, CancellationToken ct);
    Task<(long Total, List<MachineIdentity> Items)> ListAsync(int offset, int size, CancellationToken ct,
        AdminDelegation? scope = null);
    Task<(long Total, List<RoleFeatures> Items)> ChoicesAsync(int offset, int size, CancellationToken ct);
    Task<bool> WithinApplicationsAsync(string kind, Guid[] roleIds, string[] applications, CancellationToken ct);
    Task<bool> IsFactoryAsync(Guid organizationId, CancellationToken ct);
    Task<bool> IsDedicatedAsync(Guid roleId, Guid machine, CancellationToken ct);
    Task<bool> EligibleAsync(string kind, Guid[] roleIds, CancellationToken ct);
    Task<List<RoleFeatures>> AuthorizedRolesAsync(MachineIdentity identity, string application, CancellationToken ct);
}
