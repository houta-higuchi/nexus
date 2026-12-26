using Volo.Abp.ObjectMapping;
using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using PageLimits = Nexus.Iam.Pagination.PageLimits;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using static Nexus.Iam.Errors.RoleErrorCodes;

namespace Nexus.Iam.Roles;

public class RoleAppService : ApplicationService, IRoleAppService
{
    private readonly BusinessOptions business;
    private readonly DelegationAccess delegation;
    private readonly RoleFeatureEditor editor;
    private readonly IScopedRoleRepository scoped;
    private readonly IManifestRepository manifests;
    private readonly AdministratorGuard guard;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;
    private readonly ICurrentUser actor;
    private readonly RoleManager roles;
    private readonly IRoleRepository repository;
    private readonly IAdminOperationAccess authorization;
    private readonly IdentitySecurityLogManager audit;

    public RoleAppService(
        BusinessOptions business,
        DelegationAccess delegation,
        RoleFeatureEditor editor,
        IScopedRoleRepository scoped,
        IManifestRepository manifests,
        AdministratorGuard guard,
        ICurrentUser actor,
        RoleManager roles,
        IRoleRepository repository,
        IAdminOperationAccess authorization,
        IdentitySecurityLogManager audit, IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.business = business;
        this.delegation = delegation;
        this.editor = editor;
        this.scoped = scoped;
        this.manifests = manifests;
        this.mapper = mapper;
        this.guard = guard;
        this.actor = actor;
        this.roles = roles;
        this.repository = repository;
        this.authorization = authorization;
        this.audit = audit;
    }

    public virtual async Task<PageResultDto<RoleDetailDto>> GetAssignableAsync(PageInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var scope = await delegation.CurrentAsync(ct);
        var (total, rows) = await repository.ListAsync(input.GetOffset(), input.PageSize, ct, scope?.AssignableRoleIds,
            businessOnly: scope != null);
        return new(total, rows.Select(mapper.Map<RoleGrants, RoleDetailDto>).ToList());
    }

    public virtual async Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        if (await delegation.CurrentAsync(ct) is { } scope) await delegation.RequireAsync(scope.RoleIds.Contains(id));
        return new RoleDetailDto(id, await scoped.RoleNameAsync(id, ct));
    }

    public virtual async Task<RoleFeaturesDto> GetFeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        var state = await editor.FeaturesAsync(id, application, ct);
        var active = await manifests.CurrentAsync(application, ct);
        var modules = active.Select(x => x.Effective()).ToArray();
        var available = modules.SelectMany(m => m.GetProperty("features").EnumerateArray())
            .ToDictionary(f => f.GetProperty("code").GetString()!, f => f.GetProperty("name").GetString()!);
        var apis = modules.SelectMany(m => m.GetProperty("apis").EnumerateArray())
            .Where(api => api.GetProperty("mode").GetString() == "feature")
            .Select(api =>
            {
                var code = api.GetProperty("code").GetString()!;
                var permissions = application != "IAM" ? [] : AdminAccess.Required(code);
                return new FeatureApiDto(code, api.GetProperty("name").GetString()!,
                    api.GetProperty("enabled").GetBoolean() &&
                    api.GetProperty("subjects").EnumerateArray().Any(s => s.GetString() == "user"),
                    api.GetProperty("linkedFeatures"), api.TryGetProperty("requiredFeatures", out var rule) ? rule : null,
                    permissions);
            }).ToArray();
        var contributions = RoleFeatures.Contributions(active);
        var settings = state.ReadScopes();
        var options = RoleFeatures.ReadOptions(active);
        var queryOptions = RoleFeatures.QueryOptions(active);
        var queries = queryOptions.Where(settings.ContainsKey).ToArray();
        var exportOptions = RoleFeatures.ExportOptions(active);
        var exports = exportOptions.Where(key => settings.GetValueOrDefault(key + "/export") == "export").ToArray();
        var writeOptions = RoleFeatures.WriteOptions(active);
        var writes = writeOptions.Where(key => settings.GetValueOrDefault(key + "/write") == "write").ToArray();
        var reads = settings.Where(pair => options.ContainsKey(pair.Key)).ToDictionary();
        var scopes = settings.Where(pair => contributions.ContainsKey(pair.Key)).ToDictionary();
        var policies = await editor.VisiblePoliciesAsync(state, boundary, ct);
        return new RoleFeaturesDto(state.Revision(active, policies), state.Features.Where(available.ContainsKey).ToArray(),
            available, apis, scopes, contributions, state.MachineSubjects ?? [], reads, options,
            policies.Select(p => new RowPolicyDto(p.Name, p.Version, p.Read())).ToArray(), writes, writeOptions,
            business.Available(active), exports, exportOptions, queries, queryOptions);
    }

    public virtual async Task<PermissionOptionsDto> GetOptionsAsync(Guid id, string application, PermissionOptionInput input,
        CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        await editor.VisiblePoliciesAsync(await editor.FeaturesAsync(id, application, ct), boundary, ct);
        return await business.SearchAsync(await manifests.CurrentAsync(application, ct), boundary, input, ct);
    }

    public virtual async Task UpdateFeaturesAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await editor.SaveAsync(id, application, input, ct);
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
        if (await delegation.CurrentAsync(ct) is { } scope)
            return scope.Applications.Order().Select(a => a + ApplicationGrants.AccessSuffix)
                .Skip((number - 1) * PageLimits.CatalogPageSize).Take(PageLimits.CatalogPageSize).ToArray();
        return await AvailableAsync(number, ct);
    }

    public virtual async Task CreateAsync(CreateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        input.Validate();
        await SaveAsync(null, input.Name, input.Permissions, false, ct);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await guard.LockAsync(ct);
        var previous = await repository.PermissionsAsync(id, ct);
        if (await delegation.CurrentAsync(ct) is { } scope)
        {
            await delegation.RequireAsync(scope.RoleIds.Contains(id));
            var allowed = scope.Applications.Select(a => a + ApplicationGrants.AccessSuffix).ToHashSet();
            await delegation.RequireAsync(input.Permissions != null && !previous.Concat(input.Permissions).Except(allowed).Any());
        }
        if (input.Permissions != null && input.Permissions.Except(previous).Any())
            await delegation.RequireAsync(!(await delegation.BeneficiaryRolesAsync(ct)).Contains(id));
        await SaveAsync(id, null, input.Permissions, false, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await SaveAsync(id, null, null, true, ct);
    }

    private async Task SaveAsync(Guid? id, string? name, string[]? permissions, bool delete, CancellationToken ct)
    {
        var change = await roles.SaveAsync(actor.GetId(), id, name, permissions, delete, ct);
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
        var scope = await delegation.CurrentAsync(ct);
        return (await repository.ListAsync((page - 1) * PageLimits.CatalogPageSize, PageLimits.CatalogPageSize, ct, scope?.RoleIds)).Items
            .Select(r => new RoleSummaryDto(r.Id, r.Name, scope == null ? r.Permissions : r.Permissions.Where(p =>
                scope.Applications.Contains(p.Split('.')[0])).ToArray())).ToList();
    }
}
