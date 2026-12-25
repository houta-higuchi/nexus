using System.Data;
using System.Reflection;
using Nexus.Application.Authorization;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Nexus.Iam.Explanations;

[DisableAuditing]
public class ExplanationAppService : ApplicationService, IExplanationAppService
{
    private readonly IAdminOperationAccess authorization;
    private readonly AdminDecision decisions;
    private readonly ICurrentUser actor;
    private readonly ICurrentTenant tenant;
    private readonly DelegationAccess delegation;
    private readonly IExplanationResource[] resources;
    private readonly IUserDirectoryRepository users;
    private readonly IUnitOfWorkManager units;
    private readonly IdentitySecurityLogManager audit;

    public ExplanationAppService(IAdminOperationAccess authorization, AdminDecision decisions,
        ICurrentUser actor, ICurrentTenant tenant, DelegationAccess delegation,
        IEnumerable<IExplanationResource> resources, IUserDirectoryRepository users, IUnitOfWorkManager units,
        IdentitySecurityLogManager audit)
    {
        this.authorization = authorization;
        this.decisions = decisions;
        this.actor = actor;
        this.tenant = tenant;
        this.delegation = delegation;
        this.resources = resources.ToArray();
        this.users = users;
        this.units = units;
        this.audit = audit;
    }

    public virtual async Task<ExplanationDto> ExplainAsync(ExplainPermissionInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IExplanationAppService>(ct);
        return await QueryAsync(input, ct);
    }

    public virtual async Task<ExplanationDto> InspectAsync(ExplainPermissionInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IExplanationAppService>(ct);
        return await QueryAsync(input, ct);
    }

    private async Task<ExplanationDto> QueryAsync(ExplainPermissionInput input, CancellationToken ct)
    {
        if (input == null || input.Subject == Guid.Empty || input.Organization == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Application) || string.IsNullOrWhiteSpace(input.Api) ||
            string.IsNullOrWhiteSpace(input.Operation) || input.Record?.Length > 256 ||
            input.CandidateRevision != null || input.At != null) throw new BusinessException(IamErrorCodes.InvalidRequest);

        using var unit = units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
        }, requiresNew: true);
        var boundary = await delegation.UserAsync(input.Subject, ct);
        await delegation.ApplicationAsync(input.Application, ct);
        if (boundary != null)
            await delegation.RequireAsync(input.Organization is Guid org && boundary.OrganizationIds.Contains(org));
        var manager = actor.GetId();
        var directory = typeof(IUserAppService).GetMethod(nameof(IUserAppService.GetListAsync))!;
        var access = await decisions.DecideAsync(manager, Requirement(directory), directory, ct)
            ?? throw new AbpAuthorizationException();
        var predicate = (access as RowGrants)?.Rows.Predicate(manager, tenant.Id, ("User", "Read", "List"));
        var primary = await users.PrimaryOrganizationAsync(input.Subject, ct);
        if (primary == null || predicate?.Compile(preferInterpretation: true)(primary.Value, input.Subject) == false)
            throw new BusinessException(IamErrorCodes.Missing);

        var result = await EvaluateAsync(input, manager, boundary, ct);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = "PermissionExplained",
            ExtraProperties = { ["After"] = result.Outcome, ["Revision"] = result.Revision }
        });
        await unit.CompleteAsync(ct);
        return result;
    }

    private static OperationPermissionAttribute Requirement(MethodInfo operation) =>
        operation.GetCustomAttribute<OperationPermissionAttribute>() ?? throw new AbpAuthorizationException();

    private static ExplanationDto Unknown() =>
        new ExplanationDto("indeterminate", "unavailable", [new ExplanationReasonDto("resource", "unavailable")], []);

    private async Task<ExplanationDto> EvaluateAsync(ExplainPermissionInput input, Guid manager,
        Roles.AdminDelegation? boundary, CancellationToken ct)
    {
        var matches = resources.Where(r => r.GetApplication() == input.Application &&
            (input.Resource == null || r.GetResource() == input.Resource)).SelectMany(resource =>
            resource.GetOperations().Where(m => m.GetCustomAttribute<PermissionApiAttribute>() is { } api &&
                api.Code == input.Api && api.Operation == input.Operation).Select(method => (resource, method))).Take(2).ToArray();
        if (matches.Length != 1 || input.Application != "IAM" || string.IsNullOrWhiteSpace(input.Record)) return Unknown();
        var (resource, method) = matches[0];
        var visibility = resource.GetVisibility();
        var name = resource.GetResource();
        var read = visibility.GetCustomAttributes<ResourceUseAttribute>().Single(u => u.Resource == name && u.Action == "Read");
        if (await decisions.DecideAsync(manager, Requirement(visibility), visibility, ct) is not RowGrants admin)
            throw new BusinessException(IamErrorCodes.Missing);
        ExplanationRow? row;
        try
        {
            row = await resource.ResolveAsync(tenant.Id, manager, input.Subject, input.Record, ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested &&
            error is TimeoutException or HttpRequestException or System.Data.Common.DbException or OperationCanceledException)
        {
            return Unknown();
        }
        if (row == null || boundary != null && !boundary.OrganizationIds.Contains(row.Organization) ||
            !Matches(admin.Rows, manager, row, read, row.ManagerMember)) throw new BusinessException(IamErrorCodes.Missing);

        var trace = new ExplanationTrace(row, name, boundary);
        var grants = await decisions.DecideAsync(input.Subject, Requirement(method), method, ct, input.Organization, trace);
        if (trace.IsUnavailable) return Unknown();
        if (!row.SubjectAllowed) return trace.Result("deny", "delegation", "denied");
        if (grants == null) return trace.Result("deny", "operation", "denied");
        if (grants is not RowGrants granted) return Unknown();
        var uses = method.GetCustomAttributes<ResourceUseAttribute>().ToArray();
        if (uses.Any(u => u.Resource != name) || uses.Count(u => u.Purpose != "Visibility") != 1)
            return Unknown();
        foreach (var use in uses.OrderByDescending(u => u.Purpose == "Visibility"))
            if (!Matches(granted.Rows, input.Subject, row, use, row.SubjectMember))
                return trace.Result("deny", use.Purpose == "Visibility" ? "visibility" : "row", "outsideRange");

        var target = uses.Single(u => u.Purpose != "Visibility");
        var key = (target.Resource, target.Action, target.Purpose);
        var values = target.ReadFields.ToDictionary(field => field, _ => (object?)null);
        var visible = granted.Rows.Project(input.Subject, tenant.Id, key, row.Organization, row.Owner, values,
            (row.Organization, row.Level), (row.Project, row.SubjectMember)).Fields;
        var masked = granted.Rows.Describe(input.Subject, tenant.Id, key, row.Organization, row.Owner,
            target.ReadFields, input.Operation, (row.Project, row.SubjectMember)).Masked;
        var fields = target.ReadFields.ToDictionary(field => field,
            field => !visible.ContainsKey(field) ? "hidden" : masked.Contains(field) ? "masked" : "plain");
        if (target.Action != "Edit" || target.Purpose != "Save")
            return trace.Result("allow", "row", "matched", fields);

        var writable = new List<string>();
        foreach (var field in target.WriteFields)
        {
            try
            {
                granted.Rows.RequireChange(input.Subject, tenant.Id, name, target.Action, row.Organization,
                    row.Owner, row.Organization, row.Owner, [field]);
                writable.Add(field);
            }
            catch (AbpAuthorizationException)
            {
                // A denied field is omitted. The explanation never commits a proposed update.
            }
        }
        return writable.Count == 0 ? trace.Result("deny", "field", "denied") :
            trace.Result("allow", "row", "matched", fields, writable.ToArray());
    }

    private bool Matches(RowAuthorization plan, Guid user, ExplanationRow row, ResourceUseAttribute use, bool member) =>
        plan.Filter(new[] { row }.AsQueryable(), user, tenant.Id, use.Resource, r => r.Organization, r => r.Owner,
            use.Action, use.Purpose, r => r.Organization, r => r.Level, r => r.Project, _ => member).Any();
}
