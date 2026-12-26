using System.Linq.Expressions;
using Nexus.Iam.Organizations;
using System.Data;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Users;
using Nexus.Iam.Roles;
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
    private readonly IOrganizationRepository organizations;
    private readonly RoleFeatureEditor editor;
    private readonly IDelegationRepository references;
    private readonly IScopedRoleRepository assignments;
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
        IdentitySecurityLogManager audit, RoleFeatureEditor editor, IDelegationRepository references,
        IScopedRoleRepository assignments, IOrganizationRepository organizations)
    {
        this.organizations = organizations;
        this.editor = editor;
        this.references = references;
        this.assignments = assignments;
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

    public virtual async Task<SimulationDto> SimulateAsync(SimulationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IExplanationAppService>(ct);
        return await PreviewCoreAsync(input, ct);
    }

    public virtual async Task<SimulationDto> PreviewAsync(SimulationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IExplanationAppService>(ct);
        return await PreviewCoreAsync(input, ct);
    }

    public virtual async Task CommitAsync(CommitSimulationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IExplanationAppService>(ct);
        if (input?.Simulation == null || string.IsNullOrWhiteSpace(input.Baseline))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        await PreviewCoreAsync(input.Simulation, ct, input.Baseline);
    }

    private async Task<SimulationDto> PreviewCoreAsync(SimulationInput input, CancellationToken ct,
        string? expected = null)
    {
        if (input == null || input.Role == Guid.Empty || string.IsNullOrWhiteSpace(input.Application) ||
            input.Change == null || input.Samples == null || input.Samples.Length > 20)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        using var unit = units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true,
            // Acquire the write locks before taking the first snapshot of the state we are replacing.
            IsolationLevel = expected == null ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted
        }, requiresNew: true);
        if (expected != null) await editor.LockAsync(input.Application, ct);
        var (state, policy, _) = await editor.PrepareAsync(input.Role, input.Application, input.Change, true, ct);
        var boundary = await delegation.CurrentAsync(ct);
        var directory = await DirectoryAsync(ct);
        var range = directory?.Compile(preferInterpretation: true);
        var roles = new List<RoleDetailDto>();
        var visible = new List<SimulationMemberDto>();
        var sampled = new List<SimulationMemberDto>();
        var incomplete = state.MachineSubjects is { Length: > 0 };
        const int size = 256;
        const int limit = 1000;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var offset = 0; ; offset += size)
        {
            var affected = policy == null ? Array.Empty<Guid>() :
                await references.PolicyRolesAsync(input.Application, policy.Scope, offset, size, ct);
            var ids = affected.Where(id => id != input.Role).ToList();
            if (offset == 0) ids.Add(input.Role);
            if (ids.Count != 0)
            {
                var batch = ids.ToArray();
                var names = await organizations.RoleNamesAsync(batch, ct);
                var versions = (await references.FeaturesAsync(input.Application, batch, ct))
                    .ToDictionary(r => r.RoleId, r => r.Version);
                foreach (var id in batch)
                {
                    if (!names.TryGetValue(id, out var name)) throw new BusinessException(IamErrorCodes.Missing);
                    hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { id, name, version = versions.GetValueOrDefault(id) }));
                    if (roles.Count < limit) roles.Add(new RoleDetailDto(id, name));
                    else incomplete = true;
                }
                for (var skip = 0; ; skip += size)
                {
                    var rows = await assignments.MembersAsync(batch, boundary, directory, skip, size, ct);
                    foreach (var row in rows)
                    {
                        var member = new SimulationMemberDto(row.User, row.Organization, row.Role, row.Source);
                        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { member, row.Visible }));
                        if (row.Role == input.Role && input.Samples.Any(s => s?.Subject == row.User))
                            sampled.Add(member);
                        if (row.Visible && visible.Count < limit) visible.Add(member);
                        else incomplete = true;
                    }
                    if (rows.Count < size) break;
                }
            }
            if (affected.Length < size) break;
        }
        var candidate = new SimulationCandidate(state, policy, sampled.ToArray());
        var records = new List<SimulationRecordDto>();
        foreach (var sample in input.Samples)
        {
            Validate(sample);
            if (sample.Application != input.Application)
                throw new BusinessException(IamErrorCodes.InvalidRequest);
            await RequireSubjectAsync(sample, range, ct);
            var (before, after) = await EvaluateAsync(sample, actor.GetId(), boundary, ct, candidate);
            records.Add(new SimulationRecordDto(Compare(before, after), before, after));
        }
        incomplete |= visible.Any(m => !input.Samples.Any(s => s.Subject == m.Subject &&
                (s.Organization == null || m.Organization == null || s.Organization == m.Organization)));
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { tenant = tenant.Id, manager = actor.GetId(), input, records }));
        var baseline = Convert.ToHexString(hash.GetHashAndReset());
        if (expected != null)
        {
            if (expected != baseline) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
            await editor.SaveLockedAsync(input.Role, input.Application, input.Change, ct);
        }
        else
        {
            await audit.SaveAsync(new AdminSecurityLogContext
            {
                ClientId = input.Application, Action = "PermissionSimulated",
                ExtraProperties = { ["TargetId"] = input.Role, ["Revision"] = input.Change.Revision }
            });
        }
        await unit.CompleteAsync(ct);
        return new SimulationDto(roles.ToArray(), visible.ToArray(), records.ToArray(), incomplete, baseline);
    }

    private static string Compare(ExplanationDto before, ExplanationDto after)
    {
        if (before.Outcome == "indeterminate" || after.Outcome == "indeterminate") return "indeterminate";
        if (before.Outcome != after.Outcome) return after.Outcome == "allow" ? "added" : "removed";
        return before.Fields.OrderBy(p => p.Key).SequenceEqual(after.Fields.OrderBy(p => p.Key)) &&
            before.QueryFields.Count == after.QueryFields.Count && before.QueryFields.All(entry =>
                after.QueryFields.TryGetValue(entry.Key, out var next) && entry.Value.SequenceEqual(next)) &&
            before.WritableFields.Order().SequenceEqual(after.WritableFields.Order()) ? "unchanged" : "changed";
    }

    private static void Validate(ExplainPermissionInput input)
    {
        if (input == null || input.Subject == Guid.Empty || input.Organization == Guid.Empty ||
            string.IsNullOrWhiteSpace(input.Application) || string.IsNullOrWhiteSpace(input.Api) ||
            string.IsNullOrWhiteSpace(input.Operation) || input.Record?.Length > 256 ||
            input.CandidateRevision != null || input.At != null) throw new BusinessException(IamErrorCodes.InvalidRequest);
    }

    private async Task<Expression<Func<Guid, Guid, bool>>?> DirectoryAsync(CancellationToken ct)
    {
        var manager = actor.GetId();
        var directory = typeof(IUserAppService).GetMethod(nameof(IUserAppService.GetListAsync))!;
        var access = await decisions.DecideAsync(manager, Requirement(directory), directory, ct)
            ?? throw new AbpAuthorizationException();
        return (access as RowGrants)?.Rows.Predicate(manager, tenant.Id, ("User", "Read", "List"));
    }

    private async Task<AdminDelegation?> RequireSubjectAsync(ExplainPermissionInput input,
        Func<Guid, Guid, bool>? range, CancellationToken ct)
    {
        var boundary = await delegation.UserAsync(input.Subject, ct);
        await delegation.ApplicationAsync(input.Application, ct);
        if (boundary != null)
            await delegation.RequireAsync(input.Organization is Guid org && boundary.OrganizationIds.Contains(org));
        var primary = await users.PrimaryOrganizationAsync(input.Subject, ct);
        if (primary == null || range?.Invoke(primary.Value, input.Subject) == false)
            throw new BusinessException(IamErrorCodes.Missing);
        return boundary;
    }

    private async Task<ExplanationDto> QueryAsync(ExplainPermissionInput input, CancellationToken ct)
    {
        Validate(input);
        using var unit = units.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true, IsolationLevel = IsolationLevel.RepeatableRead
        }, requiresNew: true);
        var boundary = await RequireSubjectAsync(input, (await DirectoryAsync(ct))?.Compile(preferInterpretation: true), ct);
        var (result, _) = await EvaluateAsync(input, actor.GetId(), boundary, ct);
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

    private async Task<(ExplanationDto Before, ExplanationDto After)> EvaluateAsync(ExplainPermissionInput input, Guid manager,
        AdminDelegation? boundary, CancellationToken ct, SimulationCandidate? candidate = null)
    {
        var matches = resources.Where(r => r.GetApplication() == input.Application &&
            (input.Resource == null || r.GetResource() == input.Resource)).SelectMany(resource =>
            resource.GetOperations().Where(m => m.GetCustomAttribute<PermissionApiAttribute>() is { } api &&
                api.Code == input.Api && api.Operation == input.Operation).Select(method => (resource, method))).Take(2).ToArray();
        if (matches.Length != 1 || input.Application != "IAM" || string.IsNullOrWhiteSpace(input.Record)) return (Unknown(), Unknown());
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
            return (Unknown(), Unknown());
        }
        if (row == null || boundary != null && !boundary.OrganizationIds.Contains(row.Organization) ||
            !Matches(admin.Rows, manager, row, read, row.ManagerMember)) throw new BusinessException(IamErrorCodes.Missing);

        var before = await DecideRowAsync(input, name, method, row, boundary, null, ct);
        var after = candidate == null ? before :
            await DecideRowAsync(input, name, method, row, boundary, candidate, ct);
        return (before, after);
    }

    private async Task<ExplanationDto> DecideRowAsync(ExplainPermissionInput input, string name, MethodInfo method,
        ExplanationRow row, AdminDelegation? boundary, SimulationCandidate? candidate, CancellationToken ct)
    {
        var trace = new ExplanationTrace(row, name, boundary);
        var grants = await decisions.DecideAsync(input.Subject, Requirement(method), method, ct, input.Organization, trace, candidate);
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
        {
            var queries = new Dictionary<string, string[]>();
            foreach (var field in target.FilterFields.Union(target.SortFields).Union(target.AggregateFields))
            {
                var allowed = new[] { "filter", "sort", "aggregate" }.Where(permission =>
                    granted.Rows.CanQuery(input.Subject, tenant.Id, key, row.Organization, row.Owner, field, permission,
                        (row.Organization, row.Level), (row.Project, row.SubjectMember))).ToArray();
                if (allowed.Length > 0) queries.Add(field, allowed);
            }
            return trace.Result("allow", "row", "matched", fields, queryFields: queries);
        }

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
