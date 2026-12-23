using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

public interface IUserAppService : IApplicationService
{
    Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct = default);
    Task CreateAsync(CreateUserInput input, CancellationToken ct = default);
    Task UpdateAsync(Guid id, UpdateUserInput input, CancellationToken ct = default);
    Task SetActiveAsync(Guid id, SetUserActiveInput input, CancellationToken ct = default);
    Task UnlockAsync(Guid id, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid id, ResetUserPasswordInput input, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task ForceLogoutAsync(Guid id, CancellationToken ct = default);
    Task AssignRolesAsync(Guid id, AssignUserRolesInput input, CancellationToken ct = default);
}
