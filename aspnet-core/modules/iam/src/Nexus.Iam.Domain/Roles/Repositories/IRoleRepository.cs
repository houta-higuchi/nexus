using Nexus.Iam.Applications;

namespace Nexus.Iam.Roles;

public interface IRoleRepository
{
    Task<bool> AllExistAsync(string[] requested, CancellationToken ct);
    Task<string[]> AccessNamesAsync(int offset, int count, CancellationToken ct);
    Task<bool> AllApplicationsExistAsync(string[] requested, CancellationToken ct);
    Task<List<RoleGrants>> ListAsync(int page, CancellationToken ct);
    Task<string[]> ReplaceGrantsAsync(string name, string[] desired, CancellationToken ct);
    Task<List<string>> GrantsAsync(Guid userId, string code, CancellationToken ct);
    Task<List<BusinessApplication>> AccessibleAsync(Guid userId, int page, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid id, CancellationToken ct);
}
