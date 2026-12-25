using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminDecision))]
public sealed class AdminDecision : IAdminDecision, ITransientDependency
{
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly IManifestRepository manifests;

    public AdminDecision(ApplicationAccess access, IRoleRepository roles, IManifestRepository manifests)
    {
        this.access = access;
        this.roles = roles;
        this.manifests = manifests;
    }

    public async Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct)
    {
        if (!await roles.IsActiveAsync(userId, ct)) return null;
        var grants = await access.PermissionsAsync(userId, "IAM", ct);
        if (!requirement.IsGranted(grants)) return null;
        if (contract?.GetCustomAttribute<PermissionApiAttribute>() is not { } declaration) return grants;

        var active = await manifests.CurrentAsync("IAM", ct);
        var api = active.SelectMany(x => x.Effective().GetProperty("apis").EnumerateArray())
            .SingleOrDefault(x => x.GetProperty("code").GetString() == declaration.Code);
        // Only the pre-existing assignment contract works before first publication.
        if (api.ValueKind == System.Text.Json.JsonValueKind.Undefined &&
            declaration.Code == "IAM.User.AssignRoles" &&
            !active.Any(x => x.Retired?.Contains("apis:" + declaration.Code) == true))
            return grants;
        var features = await roles.DirectFeaturesAsync(userId, "IAM", ct);
        if (!FeatureRule.Allows(api, declaration.Operation, features)) return null;
        grants.UnionWith(features.Select(feature => "IAM:" + feature));
        return grants;
    }
}
