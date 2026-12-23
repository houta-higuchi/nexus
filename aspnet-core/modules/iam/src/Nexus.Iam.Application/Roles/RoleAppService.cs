using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Nexus.Iam.Permissions;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using static Nexus.Iam.Errors.IamErrorCodes;
using static Nexus.Iam.Errors.RoleErrorCodes;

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

    public virtual async Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > int.MaxValue / PageLimits.CatalogPageSize)
            throw new BusinessException(InvalidRequest);
        return await ListAsync(page ?? 1, ct);
    }

    public virtual async Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > int.MaxValue / PageLimits.CatalogPageSize)
            throw new BusinessException(InvalidRequest);
        return await AvailableAsync(page ?? 1, ct);
    }

    public virtual async Task CreateAsync(CreateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Roles);
        input.Validate();
        await SaveAsync(null, input.Name, input.Permissions, false, ct);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Roles);
        await SaveAsync(id, null, input.Permissions, false, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Roles);
        await SaveAsync(id, null, null, true, ct);
    }

    private async Task SaveAsync(Guid? id, string? name, string[]? permissions, bool delete, CancellationToken ct)
    {
        var change = await roles.SaveAsync(id, name, permissions, delete, ct);
        change.Result.ThrowIfFailed(InvalidRole, DuplicateRole, ProtectedRole);
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM", Action = change.Action,
            ExtraProperties = { ["RoleId"] = change.Id, ["Role"] = change.Name,
                ["Before"] = change.Before, ["After"] = change.After }
        });
    }

    private async Task<string[]> AvailableAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Roles);
        var features = ApplicationGrants.Features;
        var offset = (page - 1) * PageLimits.CatalogPageSize;
        var prefix = features.Skip(offset).Take(PageLimits.CatalogPageSize).ToArray();
        var access = await repository.AccessNamesAsync(Math.Max(0, offset - features.Count), PageLimits.CatalogPageSize - prefix.Length, ct);
        return [.. prefix, .. access];
    }

    private async Task<List<RoleSummaryDto>> ListAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Roles);
        return (await repository.ListAsync(page, ct))
            .Select(r => new RoleSummaryDto(r.Id, r.Name, r.Permissions)).ToList();
    }
}
