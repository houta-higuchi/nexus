using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

public sealed class DelegationAccess : ITransientDependency
{
    private readonly ICurrentUser actor;
    private readonly IDelegationRepository repository;
    private readonly IAdminAccess access;
    private readonly TimeProvider clock;

    public DelegationAccess(ICurrentUser actor, IDelegationRepository repository, IAdminAccess access, TimeProvider clock)
    {
        this.actor = actor;
        this.repository = repository;
        this.access = access;
        this.clock = clock;
    }

    public Task<bool> IsPlatformAsync(CancellationToken ct) => repository.IsPlatformAsync(actor.GetId(), ct);

    public async Task RequireAsync(bool allowed)
    {
        if (allowed) return;
        await access.RecordDenialAsync("DelegationDenied", null);
        throw new AbpAuthorizationException();
    }

    public async Task RequireGlobalAssignmentAsync(Guid userId, string[]? roles, CancellationToken ct)
    {
        await RequireUnrestrictedAsync(ct);
        if (roles == null) return;
        if (actor.GetId() == userId)
            await RequireAsync(await repository.HasRolesAsync(userId, roles, ct));
        // A time-limited manager cannot stand in for a permanent platform administrator.
        if (roles.Contains(AdministratorGuard.Role))
            await RequireAsync(await repository.FindAsync(userId, ct) == null);
    }

    public async Task RequireBusinessRoleAsync(Guid roleId, CancellationToken ct) =>
        await RequireAsync(await repository.IsBusinessRoleAsync(roleId, ct));

    public async Task RequireUnrestrictedAsync(CancellationToken ct) =>
        await RequireAsync(await CurrentAsync(ct) == null);

    public async Task<AdminDelegation?> UserAsync(Guid userId, CancellationToken ct)
    {
        var scope = await CurrentAsync(ct);
        if (scope != null)
            await RequireAsync(scope.UserIds.Contains(userId) && !await repository.IsPlatformAsync(userId, ct));
        return scope;
    }

    public async Task<AdminDelegation?> ApplicationAsync(string application, CancellationToken ct)
    {
        var scope = await CurrentAsync(ct);
        await RequireAsync(scope == null || scope.Applications.Contains(application));
        return scope;
    }

    public async Task<AdminDelegation?> CurrentAsync(CancellationToken ct)
    {
        var scope = await repository.FindAsync(actor.GetId(), ct);
        if (scope != null)
        {
            var now = clock.GetUtcNow();
            await RequireAsync(scope.StartsAt == null || scope.StartsAt <= now && now < scope.EndsAt);
        }
        return scope;
    }
}
