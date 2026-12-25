using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Auditing;
using Nexus.Iam.Manifests;
using Nexus.Iam.Explanations;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Nexus.Iam.Organizations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminDecision), typeof(AdminDecision))]
public sealed class AdminDecision : IAdminDecision, ITransientDependency
{
    private readonly BusinessOptions business;
    private readonly MandatoryPlans mandatory;
    private readonly TimeProvider clock;
    private readonly IScopedRoleRepository scoped;
    private readonly IOrganizationRepository organizations;
    private readonly ICurrentTenant tenant;
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly IManifestRepository manifests;

    public AdminDecision(ApplicationAccess access, IRoleRepository roles, IManifestRepository manifests,
        IScopedRoleRepository scoped, ICurrentTenant tenant, IOrganizationRepository organizations, TimeProvider clock,
        MandatoryPlans mandatory, BusinessOptions business)
    {
        this.business = business;
        this.mandatory = mandatory;
        this.clock = clock;
        this.scoped = scoped;
        this.organizations = organizations;
        this.tenant = tenant;
        this.access = access;
        this.roles = roles;
        this.manifests = manifests;
    }

    public Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct, Guid? organization = null) =>
        DecideAsync(userId, requirement, contract, ct, organization, null);

    internal async Task<IReadOnlySet<string>?> DecideAsync(Guid userId, OperationPermissionAttribute requirement,
        MethodInfo? contract, CancellationToken ct, Guid? organization, ExplanationTrace? trace, SimulationCandidate? candidate = null)
    {
        if (!await roles.IsActiveAsync(userId, ct)) return null;
        // Explanations and both sides of a simulation observe the same database snapshot.
        var grants = trace == null ? await access.PermissionsAsync(userId, "IAM", ct) :
            ApplicationAccess.ForApplication("IAM", await roles.GrantsAsync(userId, "IAM", ct, cacheable: false));
        trace?.Admission(grants);
        var uses = contract?.GetCustomAttributes<ResourceUseAttribute>().ToArray() ?? [];
        var profile = contract?.DeclaringType == typeof(IUserAppService) && uses.Length > 0;
        if ((uses.Length == 0 || profile) && !requirement.IsGranted(grants)) return null;
        if (uses.Length > 0 && (!grants.Contains("IAM.Access") ||
            contract?.GetCustomAttribute<PermissionApiAttribute>() == null)) return null;
        if (contract?.DeclaringType == typeof(IExplanationAppService))
        {
            // Both the gateway and the service must honor list permissions after each cutover.
            MethodInfo[] required =
            [
                typeof(IAuditAppService).GetMethod(nameof(IAuditAppService.GetListAsync))!,
                typeof(IRoleAppService).GetMethod(nameof(IRoleAppService.GetListAsync))!,
                typeof(IUserAppService).GetMethod(nameof(IUserAppService.GetListAsync))!
            ];
            foreach (var list in required)
                if (list.GetCustomAttribute<OperationPermissionAttribute>() is not { } permission ||
                    await DecideAsync(userId, permission, list, ct) == null) return null;
        }
        if (contract?.GetCustomAttribute<PermissionApiAttribute>() is not { } declaration) return grants;

        var active = (await manifests.CurrentAsync("IAM", ct)).Where(m => !IamMigration.IsCandidate(m)).ToList();
        var (moduleName, module, api) = active.Select(x => (x.Module, Content: x.Effective()))
            .SelectMany(m => m.Content.GetProperty("apis").EnumerateArray().Select(entry => (m.Module, m.Content, entry)))
            .SingleOrDefault(x => x.entry.GetProperty("code").GetString() == declaration.Code);
        var batch = profile ? IamMigration.Profiles : IamMigration.Management;
        if ((profile || IamMigration.Required(declaration.Code).Length != 0) &&
            active.Any(m => m.Module == batch) && moduleName != batch)
            return null;
        // Once any profile action is published, missing actions cannot fall back to full contacts or full writes.
        if (profile && api.ValueKind == System.Text.Json.JsonValueKind.Undefined &&
            declaration.Code is "IAM.User.List" or "IAM.User.Update" &&
            !active.Any(x => x.Effective().GetProperty("apis").EnumerateArray().Any(a =>
                IsProfile(a.GetProperty("code").GetString())) ||
                x.Retired?.Any(key => key.StartsWith("apis:") && IsProfile(key[5..])) == true))
            return grants;

        static bool IsProfile(string? code) => code is "IAM.User.List" or "IAM.User.Get" or "IAM.User.Update";

        if (uses.Length > 0)
        {
            if (organization.HasValue && !(await scoped.OrganizationsAsync(userId, ct)).ContainsKey(organization.Value))
                return null;
            if (api.ValueKind == System.Text.Json.JsonValueKind.Undefined) return null;
            var primary = (await organizations.GetMembershipAsync(userId, ct)).PrimaryId;
            var hierarchy = await scoped.HierarchyAsync(ct);
            var context = new RowContext(userId, primary, hierarchy, clock);
            var sources = await scoped.SourcesAsync(userId, ct);
            candidate?.Apply(userId, sources);
            var names = RoleScope.PolicyNames(sources, "IAM");
            var rules = await roles.PoliciesAsync("IAM", ct, names);
            if (candidate?.Policy is { } draft && names.Contains(draft.Name))
            {
                rules.RemoveAll(p => p.Name == draft.Name);
                rules.Add(draft);
            }
            var policies = rules
                .ToDictionary(p => p.Scope, p => new RowCondition(p.Read()));
            var manifest = active.Single(m => m.Module == moduleName);
            if (policies.Count != names.Length ||
                !await business.IsCurrentAsync(manifest, api, sources, policies, ct))
            {
                if (trace != null) trace.Unavailable();
                return null;
            }
            var ceilings = await roles.MandatoryAsync("IAM", moduleName, ct);
            var limits = mandatory.Bind("IAM", moduleName, module, ceilings);
            trace?.Capture(manifest.Revision, api, sources, context,
                hierarchy, rules, policies, ceilings, limits, organization);
            return RowGrants.Create(userId, tenant.Id, organization, grants, module, api, declaration.Operation, uses,
                sources, context, policies, limits, moduleName == IamMigration.Profiles);
        }
        // Only original contracts remain available before the first cutover.
        if (api.ValueKind == System.Text.Json.JsonValueKind.Undefined &&
            IamMigration.Required(declaration.Code).Length > 0 &&
            !active.Any(x => x.Retired?.Contains("apis:" + declaration.Code) == true))
            return grants;
        var features = await roles.DirectFeaturesAsync(userId, "IAM", ct);
        if (!FeatureRule.Allows(api, declaration.Operation, features)) return null;
        grants.UnionWith(features.Select(feature => "IAM:" + feature));
        return grants;
    }
}
