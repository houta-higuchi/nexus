using Nexus.Iam.Authorization;
using Nexus.Iam.Users;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Authorization;

namespace Nexus.Iam.Roles;

public class RoleManager : DomainService
{
    private readonly IRoleRepository repository;
    private readonly IdentityRoleManager roles;
    private readonly IdentityUserManager users;
    private readonly IGuidGenerator ids;
    private readonly AdministratorGuard guard;

    public RoleManager(
        IRoleRepository repository,
        IdentityRoleManager roles,
        IdentityUserManager users,
        IGuidGenerator ids,
        AdministratorGuard guard)
    {
        this.repository = repository;
        this.roles = roles;
        this.users = users;
        this.ids = ids;
        this.guard = guard;
    }

    public async Task<RoleChange> AssignAsync(Guid actor, Guid id, string[]? names, CancellationToken ct)
    {
        if (names == null) return new RoleChange(UserResult.Invalid);
        await guard.LockAsync(ct);
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return new RoleChange(UserResult.Missing);
        var requested = names.Distinct().ToArray();
        if (!await repository.AllExistAsync(requested, ct))
            return new RoleChange(UserResult.Invalid);
        var previous = await users.GetRolesAsync(user);
        if (previous.ToHashSet().SetEquals(requested)) return new RoleChange(UserResult.Saved);
        var added = requested.Except(previous).ToArray();
        if ((added.Contains(AdministratorGuard.Role) || await repository.HasMandatoryRoleAsync(added, ct)) &&
            (actor == id || !await guard.IsPlatformAsync(actor, ct)))
            throw new AbpAuthorizationException();
        if (!requested.Contains(AdministratorGuard.Role) && !await guard.CanRemoveAsync(id, ct))
            return new RoleChange(UserResult.LastAdministrator);
        if (!(await users.SetRolesAsync(user, requested)).Succeeded) return new RoleChange(UserResult.Invalid);
        if (previous.Contains(AdministratorGuard.Role)) await guard.RequireManagementAsync(ct);
        return new RoleChange(UserResult.Saved, "UserRolesChanged", id, null, previous.ToArray(), requested);
    }

    public async Task<RoleChange> SaveAsync(Guid actor, Guid? id, string? roleName, string[]? permissions, bool delete, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var name = roleName?.Trim();
        if (!delete)
        {
            if (permissions == null) return new RoleChange(UserResult.Invalid);
            var requested = permissions.Except(ApplicationGrants.Features).ToArray();
            if (!await repository.AllApplicationsExistAsync(requested, ct))
                return new RoleChange(UserResult.Invalid);
        }
        if (permissions?.Contains(ApplicationGrants.MandatoryPolicies) == true && !await guard.IsPlatformAsync(actor, ct))
            throw new AbpAuthorizationException();
        IdentityRole role;
        if (id == null)
        {
            if (name is not { Length: > 0 and <= RoleLimits.MaxNameLength }) return new RoleChange(UserResult.Invalid);
            if (await roles.FindByNameAsync(name) != null) return new RoleChange(UserResult.Duplicate);
            role = new IdentityRole(ids.Create(), name);
            if (!(await roles.CreateAsync(role)).Succeeded) return new RoleChange(UserResult.Invalid);
        }
        else
        {
            var existing = await roles.FindByIdAsync(id.Value.ToString());
            if (existing == null) return new RoleChange(UserResult.Missing);
            if (existing.Name == AdministratorGuard.Role) return new RoleChange(UserResult.LastAdministrator);
            if (await repository.HasMandatoryRoleAsync([existing.Name], ct) && !await guard.IsPlatformAsync(actor, ct))
                throw new AbpAuthorizationException();
            if (permissions?.Contains(ApplicationGrants.MandatoryPolicies) == true &&
                await users.IsInRoleAsync(await users.FindByIdAsync(actor.ToString()) ?? throw new AbpAuthorizationException(), existing.Name))
                throw new AbpAuthorizationException();
            role = existing;
        }
        var desired = permissions ?? [];
        var previous = await repository.ReplaceGrantsAsync(role.Name, desired, ct);
        if (delete && !(await roles.DeleteAsync(role)).Succeeded) return new RoleChange(UserResult.Invalid);
        if (delete) await guard.RequireManagementAsync(ct);
        return new RoleChange(UserResult.Saved, delete ? "RoleDeleted" : id == null ? "RoleCreated" : "RolePermissionsChanged",
            role.Id, role.Name, previous, desired.Distinct().ToArray());
    }
}
