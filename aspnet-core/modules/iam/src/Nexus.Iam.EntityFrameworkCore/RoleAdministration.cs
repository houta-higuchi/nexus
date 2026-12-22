using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

public record RoleInput(string? Name, string[]? Permissions);

public sealed class RoleAdministration(AdminAccess authorization, IDbContextProvider<IamDbContext> databases, IdentityRoleManager roles, IdentityUserManager users,
    IGuidGenerator ids, IdentitySecurityLogManager audit, AdministratorGuard guard) : ITransientDependency
{
    public async Task<UserResult> AssignAsync(Guid id, string[]? names, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users", "IAM.Roles");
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

    public async Task<string[]> AvailableAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        var db = await databases.GetDbContextAsync();
        var features = InitialPermissions.Names.Where(n => !n.EndsWith(".Access", StringComparison.Ordinal)).ToArray();
        var offset = (page - 1) * 50;
        var prefix = features.Skip(offset).Take(50).ToArray();
        var access = await db.Applications.OrderBy(a => a.Code).Skip(Math.Max(0, offset - features.Length))
            .Take(50 - prefix.Length).Select(a => a.Code + ".Access").ToArrayAsync(ct);
        return [.. prefix, .. access];
    }

    public async Task<object> ListAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityRole>().OrderBy(r => r.Name).ThenBy(r => r.Id)
            .Skip((page - 1) * 50).Take(50).Select(r => new
        {
            r.Id, r.Name,
            Permissions = db.Set<PermissionGrant>().Where(g => g.ProviderName == "R" && g.ProviderKey == r.Name)
                .OrderBy(g => g.Name).Select(g => g.Name).ToArray()
        }).ToListAsync(ct);
    }

    public Task<UserResult> DeleteAsync(Guid id, CancellationToken ct) => SaveCoreAsync(id, null, ct);

    public Task<UserResult> SaveAsync(Guid? id, RoleInput input, CancellationToken ct) =>
        SaveCoreAsync(id, input ?? throw new ArgumentNullException(nameof(input)), ct);

    private async Task<UserResult> SaveCoreAsync(Guid? id, RoleInput? input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        await guard.LockAsync(ct);
        var name = input?.Name?.Trim();
        var db = await databases.GetDbContextAsync();
        if (input != null)
        {
            if (input.Permissions == null) return UserResult.Invalid;
            var requested = input.Permissions.Except(InitialPermissions.Names.Where(n =>
                !n.EndsWith(".Access", StringComparison.Ordinal))).ToArray();
            if (await db.Applications.CountAsync(a => requested.Contains(a.Code + ".Access"), ct) != requested.Length)
                return UserResult.Invalid;
        }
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
