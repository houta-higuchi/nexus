using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Nexus.Iam.Applications;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Registration;

public interface IRegistrationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Applications)]
    [PermissionApi("IAM.Application.List", "查询应用", "IAM.Application.List")]
    Task<List<ApplicationSummaryDto>> GetApplicationsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Applications)]
    [PermissionApi("IAM.Application.Create", "新增应用", "IAM.Application.Create")]
    Task CreateApplicationAsync(CreateApplicationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Applications)]
    [PermissionApi("IAM.Application.Update", "修改应用", "IAM.Application.Update")]
    Task UpdateApplicationAsync(string code, UpdateApplicationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    [PermissionApi("IAM.Client.List", "查询客户端", "IAM.Client.List")]
    Task<List<ClientSummaryDto>> GetClientsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    [PermissionApi("IAM.Client.Create", "新增客户端", "IAM.Client.Create")]
    Task<ClientSecretDto> CreateClientAsync(CreateClientInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    [PermissionApi("IAM.Client.Rotate", "客户端轮换密钥", "IAM.Client.Rotate")]
    Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    [PermissionApi("IAM.Client.Update", "修改客户端", "IAM.Client.Update")]
    Task UpdateClientAsync(string id, UpdateClientInput input, CancellationToken ct = default);
}
