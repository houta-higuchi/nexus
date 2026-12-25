using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminDecision))]
public sealed class AdminDecision : IAdminDecision, ITransientDependency
{
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;

    public AdminDecision(ApplicationAccess access, IRoleRepository roles)
    {
        this.access = access;
        this.roles = roles;
    }

    public async Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct)
    {
        if (!await roles.IsActiveAsync(userId, ct)) return null;
        var grants = await access.PermissionsAsync(userId, "IAM", ct);
        return requirement.IsGranted(grants) ? grants : null;
    }
}
