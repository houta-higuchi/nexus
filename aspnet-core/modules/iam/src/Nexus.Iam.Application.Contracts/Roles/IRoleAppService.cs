using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IRoleAppService : IApplicationService
{
    Task<List<RoleSummary>> GetListAsync(int? page, CancellationToken ct = default);
    Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct = default);
    Task CreateAsync(RoleInput input, CancellationToken ct = default);
    Task UpdateAsync(Guid id, RoleInput input, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
