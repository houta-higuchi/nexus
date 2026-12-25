using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IMandatoryPolicyAppService : IApplicationService
{
    [OperationPermission(IamPermissions.MandatoryPolicies)]
    Task<MandatoryPolicyDto> GetAsync(string application, string module, string resource, CancellationToken ct = default);

    [OperationPermission(IamPermissions.MandatoryPolicies)]
    Task UpdateAsync(string application, string module, string resource, UpdateMandatoryPolicyInput input,
        CancellationToken ct = default);
}
