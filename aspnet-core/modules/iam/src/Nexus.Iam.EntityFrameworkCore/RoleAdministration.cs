using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

public record RoleInput(string? Name, string[]? Permissions);

public sealed class RoleAdministration(IDbContextProvider<IamDbContext> databases, IdentityRoleManager roles, IdentityUserManager users,
    IGuidGenerator ids, IdentitySecurityLogManager audit, AdministratorGuard guard) : ITransientDependency
{
    public async Task<UserResult> AssignAsync(Guid id, string[]? names, CancellationToken ct)
    {
        if (names == null) return UserResult.Invalid;
        await guard.LockAsync(ct);
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        var requested = names.Distinct().ToArray();
        var db = await databases.GetDbContextAsync();
        if (await db.Set<IdentityRole>().CountAsync(r => requested.Contains(r.Name), ct) != requested.Length)
            return UserResult.Invalid;
        var previous = await users.GetRolesAsync(user);
        if (previous.ToHashSet().SetEquals(requested)) return UserResult.Saved;
        if (!requested.Contains(AdministratorGuard.Role) && !await guard.CanRemoveAsync(id, ct))
            return UserResult.LastAdministrator;
        if (!(await users.SetRolesAsync(user, requested)).Succeeded) return UserResult.Invalid;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM", Action = "UserRolesChanged",
            ExtraProperties = { ["TargetUserId"] = id, ["Before"] = previous.ToArray(), ["After"] = requested }
        });
        return UserResult.Saved;
    }

    public async Task<string[]> AvailableAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var access = await db.Applications.OrderBy(a => a.Code).Select(a => a.Code + ".Access").ToArrayAsync(ct);
        return access.Concat(InitialPermissions.Names.Where(n => !n.EndsWith(".Access", StringComparison.Ordinal))).ToArray();
    }

    public async Task<object> ListAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityRole>().OrderBy(r => r.Name).Select(r => new
        {
            r.Id, r.Name,
            Permissions = db.Set<PermissionGrant>().Where(g => g.ProviderName == "R" && g.ProviderKey == r.Name)
                .OrderBy(g => g.Name).Select(g => g.Name).ToArray()
        }).ToListAsync(ct);
    }

    public async Task<UserResult> SaveAsync(Guid? id, RoleInput? input, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var name = input?.Name?.Trim();
        if (input != null && (input.Permissions == null ||
            input.Permissions.Except(await AvailableAsync(ct)).Any())) return UserResult.Invalid;
        IdentityRole role;
        if (id == null)
        {
            if (name is not { Length: > 0 and <= 64 }) return UserResult.Invalid;
            if (await roles.FindByNameAsync(name) != null) return UserResult.Duplicate;
            role = new IdentityRole(ids.Create(), name);
            if (!(await roles.CreateAsync(role)).Succeeded) return UserResult.Invalid;
        }
        else
        {
            var existing = await roles.FindByIdAsync(id.Value.ToString());
            if (existing == null) return UserResult.Missing;
            if (existing.Name == AdministratorGuard.Role) return UserResult.LastAdministrator;
            role = existing;
        }
        var db = await databases.GetDbContextAsync();
        var current = await db.Set<PermissionGrant>().Where(g => g.ProviderName == "R" && g.ProviderKey == role.Name)
            .ToListAsync(ct);
        var desired = input?.Permissions ?? [];
        db.RemoveRange(current.Where(g => !desired.Contains(g.Name)));
        foreach (var permission in desired.Except(current.Select(g => g.Name)))
            db.Add(new PermissionGrant(ids.Create(), permission, "R", role.Name));
        if (input == null && !(await roles.DeleteAsync(role)).Succeeded) return UserResult.Invalid;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM",
            Action = input == null ? "RoleDeleted" : id == null ? "RoleCreated" : "RolePermissionsChanged",
            ExtraProperties = { ["RoleId"] = role.Id, ["Role"] = role.Name,
                ["Before"] = current.Select(g => g.Name).ToArray(), ["After"] = desired.Distinct().ToArray() }
        });
        return UserResult.Saved;
    }
}
