namespace Nexus.Iam.Organizations;

public interface IOrganizationRepository
{
    Task<List<Organization>> ListAsync(int page, int size, CancellationToken ct);
    Task<OrganizationTree> LockBranchAsync(Guid? id, Guid? parentId, CancellationToken ct);
    Task AddAsync(Organization node);
    Task<UserMembership> GetMembershipAsync(Guid userId, CancellationToken ct);
    Task<OrganizationTree> LockAssignmentsAsync(Guid[] organizationIds, CancellationToken ct);
    Task<bool> HasMembersAsync(Guid id, CancellationToken ct);
    Task AddMembershipAsync(UserMembership member);
}
