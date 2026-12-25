using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Authorization;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Nexus.Iam.Explanations;

[ExposeServices(typeof(IExplanationResource))]
public sealed class UserExplanationResource : IExplanationResource, ITransientDependency
{
    private readonly IUserDirectoryRepository users;
    private readonly DelegationAccess delegation;
    private readonly IDelegationRepository scopes;
    private readonly ICurrentTenant tenant;
    private readonly TimeProvider clock;

    public UserExplanationResource(IUserDirectoryRepository users, DelegationAccess delegation,
        IDelegationRepository scopes, ICurrentTenant tenant, TimeProvider clock)
    {
        this.users = users;
        this.delegation = delegation;
        this.scopes = scopes;
        this.tenant = tenant;
        this.clock = clock;
    }

    public string GetApplication() => "IAM";
    public string GetResource() => "User";
    public MethodInfo GetVisibility() => typeof(IUserAppService).GetMethod(nameof(IUserAppService.GetListAsync))!;
    public IReadOnlyList<MethodInfo> GetOperations()
    {
        return [GetVisibility(), typeof(IUserAppService).GetMethod(nameof(IUserAppService.GetAsync))!,
            typeof(IUserAppService).GetMethod(nameof(IUserAppService.UpdateAsync))!];
    }

    public async Task<ExplanationRow?> ResolveAsync(Guid? tenant, Guid manager, Guid subject, string record, CancellationToken ct)
    {
        if (tenant != this.tenant.Id || !Guid.TryParseExact(record, "D", out var id)) return null;
        await delegation.UserAsync(id, ct);
        var primary = await users.PrimaryOrganizationAsync(id, ct);
        if (primary == null) return null;
        var assignment = await scopes.FindAsync(subject, ct);
        var now = clock.GetUtcNow();
        var allowed = assignment == null || assignment.UserIds.Contains(id) &&
            (assignment.StartsAt == null || assignment.StartsAt <= now && now < assignment.EndsAt) &&
            !await scopes.IsPlatformAsync(id, ct);
        return new ExplanationRow(primary.Value, id, subjectAllowed: allowed);
    }
}
