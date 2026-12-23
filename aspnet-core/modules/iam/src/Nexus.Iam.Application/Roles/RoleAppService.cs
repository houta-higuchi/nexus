using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using static Nexus.Iam.Errors.RoleErrorCodes;

namespace Nexus.Iam.Roles;

public class RoleAppService : ApplicationService, IRoleAppService
{
    private readonly RoleManager roles;
    private readonly IRoleRepository repository;
    private readonly IAdminOperationAccess authorization;
    private readonly IdentitySecurityLogManager audit;

    public RoleAppService(
        RoleManager roles,
        IRoleRepository repository,
        IAdminOperationAccess authorization,
        IdentitySecurityLogManager audit)
    {
        this.roles = roles;
        this.repository = repository;
        this.authorization = authorization;
        this.audit = audit;
    }

    public virtual async Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Catalog(page);
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        return await ListAsync(number, ct);
    }

    public virtual async Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Catalog(page);
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        return await AvailableAsync(number, ct);
    }

    public virtual async Task CreateAsync(CreateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        input.Validate();
        await SaveAsync(null, input.Name, input.Permissions, false, ct);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await SaveAsync(id, null, input.Permissions, false, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await SaveAsync(id, null, null, true, ct);
    }

    private async Task SaveAsync(Guid? id, string? name, string[]? permissions, bool delete, CancellationToken ct)
    {
        var change = await roles.SaveAsync(id, name, permissions, delete, ct);
        change.Result.ThrowIfFailed(InvalidRole, DuplicateRole, ProtectedRole);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = change.Action,
            ExtraProperties = { ["RoleId"] = change.Id, ["Role"] = change.Name,
                ["Before"] = change.Before, ["After"] = change.After }
        });
    }

    private async Task<string[]> AvailableAsync(int page, CancellationToken ct)
    {
        var features = ApplicationGrants.Features;
        var offset = (page - 1) * PageLimits.CatalogPageSize;
        var prefix = features.Skip(offset).Take(PageLimits.CatalogPageSize).ToArray();
        var access = await repository.AccessNamesAsync(Math.Max(0, offset - features.Count), PageLimits.CatalogPageSize - prefix.Length, ct);
        return [.. prefix, .. access];
    }

    private async Task<List<RoleSummaryDto>> ListAsync(int page, CancellationToken ct)
    {
        return (await repository.ListAsync(page, ct))
            .Select(r => new RoleSummaryDto(r.Id, r.Name, r.Permissions)).ToList();
    }
}
