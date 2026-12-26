using System.Linq.Expressions;
namespace Nexus.Iam.Roles;

public interface IScopedRoleRepository
{
    Task<string> RoleNameAsync(Guid roleId, CancellationToken ct);
    Task AddAsync(ScopedRoleAssignment assignment, CancellationToken ct);
    Task<(long Total, List<ScopedRoleAssignment> Items)> ListAsync(Guid userId, int offset, int size, CancellationToken ct, AdminDelegation? scope = null);
    Task<(long Total, List<ScopedRoleAssignment> Items)> HistoryAsync(Guid userId, int offset, int size, CancellationToken ct, AdminDelegation? scope = null);
    Task<ScopedRoleAssignment> GetAsync(Guid userId, Guid id, CancellationToken ct);
    Task<List<ScopedRoleAssignment>> DepartingAsync(Guid userId, Guid[] remaining, CancellationToken ct);
    Task<Dictionary<Guid, string>> OrganizationsAsync(Guid userId, CancellationToken ct);
    Task<List<Nexus.Iam.Organizations.Organization>> HierarchyAsync(CancellationToken ct);
    Task<List<(Guid Role, Guid User, Guid? Organization, string Source, bool Visible)>> MembersAsync(
        Guid[] roles, AdminDelegation? boundary, Expression<Func<Guid, Guid, bool>>? range,
        int offset, int size, CancellationToken ct);
    Task<List<RoleScope>> SourcesAsync(Guid userId, CancellationToken ct);
}
