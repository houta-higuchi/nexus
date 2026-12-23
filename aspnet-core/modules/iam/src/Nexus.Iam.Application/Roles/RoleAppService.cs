using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Roles;

public class RoleAppService : ApplicationService, IRoleAppService
{
    private readonly RoleManager roles;
    private readonly IRoleRepository repository;
    private readonly IAdminAccess authorization;
    private readonly IdentitySecurityLogManager audit;

    public RoleAppService(
        RoleManager roles,
        IRoleRepository repository,
        IAdminAccess authorization,
        IdentitySecurityLogManager audit)
    {
        this.roles = roles;
        this.repository = repository;
        this.authorization = authorization;
        this.audit = audit;
    }

    public virtual async Task<List<RoleSummary>> GetListAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > int.MaxValue / IamLimits.CatalogPageSize)
            throw new BusinessException(InvalidRequest);
        return await ListAsync(page ?? 1, ct);
    }

    public virtual async Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > int.MaxValue / IamLimits.CatalogPageSize)
            throw new BusinessException(InvalidRequest);
        return await AvailableAsync(page ?? 1, ct);
    }

    public virtual async Task CreateAsync(RoleInput input, CancellationToken ct)
    {
        await SaveAsync(null, input, ct);
    }

    public virtual async Task UpdateAsync(Guid id, RoleInput input, CancellationToken ct)
    {
        await SaveAsync(id, input, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await SaveAsync(id, null, ct);
    }

    private async Task SaveAsync(Guid? id, RoleInput? input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        var change = await roles.SaveAsync(id, input?.Name, input?.Permissions, input == null, ct);
        change.Result.Check(InvalidRole, DuplicateRole, ProtectedRole);
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM", Action = change.Action,
            ExtraProperties = { ["RoleId"] = change.Id, ["Role"] = change.Name,
                ["Before"] = change.Before, ["After"] = change.After }
        });
    }

    private async Task<string[]> AvailableAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        var features = PermissionNames.Names.Where(n => !n.EndsWith(".Access", StringComparison.Ordinal)).ToArray();
        var offset = (page - 1) * 50;
        var prefix = features.Skip(offset).Take(50).ToArray();
        var access = await repository.AccessNamesAsync(Math.Max(0, offset - features.Length), 50 - prefix.Length, ct);
        return [.. prefix, .. access];
    }

    private async Task<List<RoleSummary>> ListAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Roles");
        return (await repository.ListAsync(page, ct))
            .Select(r => new RoleSummary(r.Id, r.Name, r.Permissions)).ToList();
    }
}
