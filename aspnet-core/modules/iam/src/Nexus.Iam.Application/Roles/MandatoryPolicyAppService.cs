using System.Text.Json;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace Nexus.Iam.Roles;

public class MandatoryPolicyAppService : ApplicationService, IMandatoryPolicyAppService
{
    private readonly AdministratorGuard guard;
    private readonly IAdminOperationAccess access;
    private readonly DelegationAccess delegation;
    private readonly IRoleRepository roles;
    private readonly IManifestRepository manifests;
    private readonly MandatoryPlans plans;
    private readonly IdentitySecurityLogManager audit;
    private readonly IGuidGenerator ids;

    public MandatoryPolicyAppService(AdministratorGuard guard, IAdminOperationAccess access, IRoleRepository roles, IManifestRepository manifests,
        MandatoryPlans plans, IdentitySecurityLogManager audit, IGuidGenerator ids, DelegationAccess delegation)
    {
        this.guard = guard;
        this.access = access;
        this.delegation = delegation;
        this.roles = roles;
        this.manifests = manifests;
        this.plans = plans;
        this.audit = audit;
        this.ids = ids;
    }

    public virtual async Task<MandatoryPolicyDto> GetAsync(string application, string module, string resource, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMandatoryPolicyAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        var (manifest, policy) = await ReadAsync(application, module, resource, ct);
        var options = plans.Available(application, module, resource, manifest);
        return new MandatoryPolicyDto(policy?.Version ?? 0, options.Keys.Order(StringComparer.Ordinal).ToArray(),
            policy?.Executor, policy?.CompanyId, policy?.MaximumLevel);
    }

    [UnitOfWork(true)]
    public virtual async Task UpdateAsync(string application, string module, string resource,
        UpdateMandatoryPolicyInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMandatoryPolicyAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        if (!await manifests.LockApplicationAsync(application, ct)) throw new BusinessException(IamErrorCodes.Missing);
        var (manifest, current) = await ReadAsync(application, module, resource, ct);
        if (!input.Version.HasValue || !input.MaximumLevel.HasValue || string.IsNullOrWhiteSpace(input.Executor) ||
            !plans.Available(application, module, resource, manifest).ContainsKey(input.Executor))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        if (current != null && current.Version == input.Version &&
            (current.Executor != input.Executor || current.CompanyId != input.CompanyId ||
                input.MaximumLevel > current.MaximumLevel))
        {
            var held = await delegation.BeneficiaryFeaturesAsync(application, ct);
            await delegation.RequireAsync(!held.Any(role => role.UsesResource(manifest, resource)));
        }
        var policy = current ?? new MandatoryPolicy(ids.Create(), application, module, resource);
        var before = Describe(policy);
        policy.Replace(input.Version.Value, input.Executor, input.CompanyId, input.MaximumLevel.Value);
        plans.Bind(application, module, manifest, [policy]);
        if (current == null) await roles.AddAsync(policy);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = application, Action = "MandatoryPolicyChanged",
            ExtraProperties = { ["TargetId"] = module + "/" + resource, ["Before"] = before, ["After"] = Describe(policy) }
        });
    }

    private static string Describe(MandatoryPolicy policy) => policy.Version == 0 ? "v0" :
        $"v{policy.Version} {policy.Executor} {policy.CompanyId} ≤ {policy.MaximumLevel}";

    private async Task<(JsonElement Manifest, MandatoryPolicy? Policy)> ReadAsync(string application, string module,
        string resource, CancellationToken ct)
    {
        var manifest = (await manifests.CurrentAsync(application, ct)).SingleOrDefault(x => x.Module == module)?.Effective()
            ?? throw new BusinessException(IamErrorCodes.Missing);
        if (!manifest.GetProperty("resources").EnumerateArray().Any(r =>
            r.GetProperty("code").GetString() == resource && r.GetProperty("classification").GetString() == "controlled"))
            throw new BusinessException(IamErrorCodes.Missing);
        return (manifest, (await roles.MandatoryAsync(application, module, ct)).SingleOrDefault(p => p.Resource == resource));
    }
}
