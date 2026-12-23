using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

public interface IUserAppService : IApplicationService
{
    Task<PageResult<UserSummary>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct = default);
    Task CreateAsync(NewUser input, CancellationToken ct = default);
    Task UpdateAsync(Guid id, UserProfile input, CancellationToken ct = default);
    Task SetActiveAsync(Guid id, Activation input, CancellationToken ct = default);
    Task UnlockAsync(Guid id, CancellationToken ct = default);
    Task ResetPasswordAsync(Guid id, PasswordReset input, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task ForceLogoutAsync(Guid id, CancellationToken ct = default);
    Task AssignRolesAsync(Guid id, Membership input, CancellationToken ct = default);
}
