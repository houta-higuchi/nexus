using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminDecision))]
public sealed class AdminDecision : IAdminDecision, ITransientDependency
{
    private readonly IScopedRoleRepository scoped;
    private readonly ICurrentTenant tenant;
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly IManifestRepository manifests;

    public AdminDecision(ApplicationAccess access, IRoleRepository roles, IManifestRepository manifests,
        IScopedRoleRepository scoped, ICurrentTenant tenant)
    {
        this.scoped = scoped;
        this.tenant = tenant;
        this.access = access;
        this.roles = roles;
        this.manifests = manifests;
    }

    public async Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct, Guid? organization = null)
    {
        if (!await roles.IsActiveAsync(userId, ct)) return null;
        var grants = await access.PermissionsAsync(userId, "IAM", ct);
        var uses = contract?.GetCustomAttributes<ResourceUseAttribute>().ToArray() ?? [];
        if (uses.Length == 0 && !requirement.IsGranted(grants)) return null;
        if (uses.Length > 0 && (!grants.Contains("IAM.Access") ||
            contract?.GetCustomAttribute<PermissionApiAttribute>() == null)) return null;
        if (contract?.GetCustomAttribute<PermissionApiAttribute>() is not { } declaration) return grants;

        var active = await manifests.CurrentAsync("IAM", ct);
        var api = active.SelectMany(x => x.Effective().GetProperty("apis").EnumerateArray())
            .SingleOrDefault(x => x.GetProperty("code").GetString() == declaration.Code);
        if (uses.Length > 0)
        {
            if (organization.HasValue && !(await scoped.OrganizationsAsync(userId, ct)).ContainsKey(organization.Value))
                return null;
            return RowGrants.Create(userId, tenant.Id, organization, grants, api, declaration.Operation, uses,
                await scoped.SourcesAsync(userId, ct), await scoped.ChildrenAsync(ct));
        }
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
