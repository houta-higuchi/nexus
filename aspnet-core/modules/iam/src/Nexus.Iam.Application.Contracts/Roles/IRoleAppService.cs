using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IRoleAppService : IApplicationService
{
    Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct = default);
    Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct = default);
    Task CreateAsync(CreateRoleInput input, CancellationToken ct = default);
    Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
