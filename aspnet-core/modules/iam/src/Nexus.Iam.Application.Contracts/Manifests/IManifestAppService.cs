using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;

namespace Nexus.Iam.Manifests;

public interface IManifestAppService : IApplicationService
{
    // Protocol permission only. This capability is never granted to a user role.
    [OperationPermission("IAM.Manifest.Publish")]
    [DisableAuditing]
    Task<RevisionDto> PublishAsync(string application, string module, PublishManifestInput? input,
        string? authorization, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Applications)]
    Task<ManifestCatalogDto> GetAsync(string application, string module, string? code, CancellationToken ct = default);
}
