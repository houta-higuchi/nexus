using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public sealed class RoleChange
{
    private readonly UserResult _result;
    private readonly string? _action;
    private readonly Guid? _id;
    private readonly string? _name;
    private readonly string[]? _before;
    private readonly string[]? _after;

    public RoleChange(
        UserResult result,
        string? action = null,
        Guid? id = null,
        string? name = null,
        string[]? before = null,
        string[]? after = null)
    {
        _result = result;
        _action = action;
        _id = id;
        _name = name;
        _before = before;
        _after = after;
    }

    public UserResult Result
    {
        get { return _result; }
    }

    public string? Action
    {
        get { return _action; }
    }

    public Guid? Id
    {
        get { return _id; }
    }

    public string? Name
    {
        get { return _name; }
    }

    public string[]? Before
    {
        get { return _before; }
    }

    public string[]? After
    {
        get { return _after; }
    }
}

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

    public async Task<RoleChange> AssignAsync(Guid id, string[]? names, CancellationToken ct)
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
        if (!requested.Contains(AdministratorGuard.Role) && !await guard.CanRemoveAsync(id, ct))
            return new RoleChange(UserResult.LastAdministrator);
        if (!(await users.SetRolesAsync(user, requested)).Succeeded) return new RoleChange(UserResult.Invalid);
        return new RoleChange(UserResult.Saved, "UserRolesChanged", id, null, previous.ToArray(), requested);
    }

    public async Task<RoleChange> SaveAsync(Guid? id, string? roleName, string[]? permissions, bool delete, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var name = roleName?.Trim();
        if (!delete)
        {
            if (permissions == null) return new RoleChange(UserResult.Invalid);
            var requested = permissions.Except(PermissionNames.Names.Where(n =>
                !n.EndsWith(".Access", StringComparison.Ordinal))).ToArray();
            if (!await repository.AllApplicationsExistAsync(requested, ct))
                return new RoleChange(UserResult.Invalid);
        }
        IdentityRole role;
        if (id == null)
        {
            if (name is not { Length: > 0 and <= 64 }) return new RoleChange(UserResult.Invalid);
            if (await roles.FindByNameAsync(name) != null) return new RoleChange(UserResult.Duplicate);
            role = new IdentityRole(ids.Create(), name);
            if (!(await roles.CreateAsync(role)).Succeeded) return new RoleChange(UserResult.Invalid);
        }
        else
        {
            var existing = await roles.FindByIdAsync(id.Value.ToString());
            if (existing == null) return new RoleChange(UserResult.Missing);
            if (existing.Name == AdministratorGuard.Role) return new RoleChange(UserResult.LastAdministrator);
            role = existing;
        }
        var desired = permissions ?? [];
        var previous = await repository.ReplaceGrantsAsync(role.Name, desired, ct);
        if (delete && !(await roles.DeleteAsync(role)).Succeeded) return new RoleChange(UserResult.Invalid);
        return new RoleChange(UserResult.Saved, delete ? "RoleDeleted" : id == null ? "RoleCreated" : "RolePermissionsChanged",
            role.Id, role.Name, previous, desired.Distinct().ToArray());
    }
}
