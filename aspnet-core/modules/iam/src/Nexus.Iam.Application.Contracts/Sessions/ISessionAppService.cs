using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Sessions;

public interface ISessionAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Sessions, DeniedAction = "SessionQueryDenied")]
    [PermissionApi("IAM.Session.List", "查询会话", "IAM.Session.List")]
    Task<PageResultDto<DeviceSummaryDto>> GetListAsync(int? page, CancellationToken ct = default);
}
