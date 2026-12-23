using Nexus.Iam.Pagination;
using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Sessions;

[RemoteService(false)]
public interface ISessionLifecycleAppService : IApplicationService
{
    Task<Guid> CreateAsync(Guid userId, string? device = null);
    Task<PageResultDto<DeviceSummaryDto>> OnlineAsync(Guid? owner, Guid? current, int page, CancellationToken ct);
    Task<bool> ValidateAsync(SessionIdentityInput? identity, bool activity, CancellationToken ct);
    Task<Guid?> LogoutAsync(SessionIdentityInput? identity, string application, CancellationToken ct);
    Task<bool> EndDeviceAsync(Guid owner, Guid id, Guid current, CancellationToken ct);
}
