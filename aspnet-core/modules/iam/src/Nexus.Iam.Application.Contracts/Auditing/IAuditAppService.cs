using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Auditing;

public interface IAuditAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Audit)]
    [PermissionApi("IAM.Audit.List", "查询审计", "IAM.Audit.List")]
    Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page,
        string? decisionId = null, string? chainRequestId = null, CancellationToken ct = default);
}
