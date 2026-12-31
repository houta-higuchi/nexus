using Nexus.File.Errors;
using System.Security.Cryptography;
using System.Text.Json;
using Nexus.File.FileReads;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Volo.Abp.Application.Services;
using Volo.Abp.Guids;
using Volo.Abp.Timing;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;

namespace Nexus.File.VersionGrants;

public class VersionGrantAppService : ApplicationService, IVersionGrantAppService
{
    private readonly IFileLauncher launcher;
    private readonly IVersionGrantRepository grants;
    private readonly IVersionGrantRequest request;
    private readonly IConfiguration settings;
    private readonly IClock clock;
    private readonly IGuidGenerator ids;
    private readonly ILogger<VersionGrantAppService> log;
    private readonly ICorrelationIdProvider correlations;

    public VersionGrantAppService(IFileLauncher launcher, IVersionGrantRepository grants, IVersionGrantRequest request, IConfiguration settings,
        IGuidGenerator ids, IClock clock, ILogger<VersionGrantAppService> log, ICorrelationIdProvider correlations)
    {
        this.launcher = launcher;
        this.grants = grants;
        this.request = request;
        this.settings = settings;
        this.ids = ids;
        this.clock = clock;
        this.log = log;
        this.correlations = correlations;
    }

    private static GrantAssignment Assignment(JsonElement row) => new GrantAssignment(
        row.GetProperty("roleId").GetGuid(), row.GetProperty("organizationId").Deserialize<Guid?>(),
        row.GetProperty("source").GetString()!, row.GetProperty("sourceId").GetString()!,
        row.GetProperty("feature").GetString()!, row.GetProperty("purpose").GetString()!,
        row.GetProperty("mandatory").GetProperty("type").GetString()!);

    private List<(Guid? Organization, string Purpose, bool Create, bool Revoke)> Management(
        JsonElement decision, Guid file, Guid? version, bool optional = false)
    {
        var matches = new List<(Guid?, string, bool, bool)>();
        var principal = decision.TryGetProperty("subject", out var subject) ? subject : decision;
        var section = version.HasValue ? "GrantAdministrators" : "WholeGrantAdministrators";
        foreach (var row in principal.GetProperty("assignments").EnumerateArray())
        {
            var role = row.GetProperty("roleId").GetGuid();
            var org = row.GetProperty("organizationId").Deserialize<Guid?>();
            bool Hint(string code) => row.TryGetProperty("previewOperations", out var preview) &&
                preview.EnumerateArray().Any(value => value.GetString() == code);
            foreach (var boundary in settings.GetSection("File:Authorization:" + section).GetChildren())
            {
                if (!Guid.TryParse(boundary["FileId"], out var f) || file != f ||
                    (version.HasValue ? !Guid.TryParse(boundary["VersionId"], out var v) || version != v : boundary["VersionId"] != null) ||
                    !Guid.TryParse(boundary["RoleId"], out var r) || role != r) continue;
                if (org is Guid organization
                    ? boundary["Scope"] != "organization" || !Guid.TryParse(boundary["OrganizationId"], out var o) || o != organization
                    : boundary["Scope"] != "global" || boundary["OrganizationId"] != null) continue;
                foreach (var purpose in boundary.GetSection("Purposes").GetChildren())
                    if (purpose.Value is "qa" or "preview" or "download" ||
                        purpose.Value == "index" && org == null)
                        matches.Add((org, purpose.Value, Hint(version.HasValue ? "File.VersionGrant.Create" : "File.VersionGrant.GrantAll"),
                            Hint(version.HasValue ? "File.VersionGrant.Revoke" : "File.VersionGrant.RevokeAll")));
            }
        }
        if (!optional && matches.Count == 0) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        return matches;
    }

    private void Audit(JsonElement decision, Guid file, Guid? version, Guid? grantId = null, string? purpose = null)
    {
        log.LogInformation("Version grant {Operation} actor {Actor} file {FileId} version {VersionId} purpose {Purpose} grant {GrantId} decision {DecisionId} correlation {CorrelationId}",
            (decision.TryGetProperty("entry", out var api) ? api : decision).GetProperty("operation").GetString(),
            (decision.TryGetProperty("subject", out var subject) ? subject : decision).GetProperty("subjectId").GetGuid(), file, version,
            purpose, grantId, decision.GetProperty("decisionId").GetString(), correlations.Get());
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<LaunchReceiptDto> LaunchAsync(FileSelectionInput input, CancellationToken ct)
    {
        var (site, eligibility) = request.Selection(null, "File.Qa.Launch", input);
        var versions = input.Versions().Select(item => item.VersionId).ToArray();
        using (var unit = UnitOfWorkManager.Begin(isTransactional: false))
        {
            var scope = site.GetProperty("subject").GetProperty("assignments").EnumerateArray()
                .Select(a => (a.GetProperty("roleId").GetGuid(), a.GetProperty("organizationId").Deserialize<Guid?>())).ToHashSet();
            var assignments = eligibility.GetProperty("assignments").EnumerateArray().Select(Assignment)
                .Where(a => scope.Contains((a.RoleId, a.OrganizationId))).ToArray();
            var rows = await grants.ChoicesAsync(null, assignments, ct, versions);
            // A duplicate marked current must still match the current pointer in this snapshot.
            foreach (var item in input.Items)
            {
                if (!rows.Any(v => v.File == item.FileId && v.Version == item.VersionId &&
                    (item.Selection == "fixed" || v.Current))) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
            }
            await unit.CompleteAsync(ct);
        }
        return await launcher.IssueAsync(input, ct);
    }

    public virtual Task<FileChoicesDto> CurrentAsync(string? cursor, CancellationToken ct) =>
        ChoicesAsync(null, cursor, ct);

    public virtual Task<FileChoicesDto> VersionsAsync(Guid fileId, string? cursor, CancellationToken ct) =>
        ChoicesAsync(fileId, cursor, ct);

    private async Task<FileChoicesDto> ChoicesAsync(Guid? file, string? cursor, CancellationToken ct)
    {
        var operation = file.HasValue ? "File.Qa.Versions" : "File.Qa.Current";
        var (site, eligibility) = request.Selection(file, operation, cursor);
        var subject = site.GetProperty("subject");
        var scope = subject.GetProperty("assignments").EnumerateArray().Where(a =>
                a.GetProperty("previewOperations").EnumerateArray().Any(v => v.GetString() == "File.Qa.Launch"))
            .Select(a => (a.GetProperty("roleId").GetGuid(), a.GetProperty("organizationId").Deserialize<Guid?>())).ToHashSet();
        var assignments = eligibility.GetProperty("assignments").EnumerateArray().Select(Assignment)
            .Where(a => scope.Contains((a.RoleId, a.OrganizationId))).ToArray();
        const int limit = 50;
        var offset = 0;
        if (cursor != null && (!int.TryParse(cursor.Split('.')[0], out offset) || offset <= 0 || offset % limit != 0))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Cursor);
        var rows = await grants.ChoicesAsync(file, assignments, ct, offset: offset);
        var revision = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor = subject.GetProperty("subjectId"), entry = site.GetProperty("entry"), file,
            roles = assignments.Select(a => new { a.RoleId, a.OrganizationId }).Distinct().OrderBy(a => a.RoleId).ThenBy(a => a.OrganizationId),
            stamp = rows.FirstOrDefault()?.Revision
        })));
        if (cursor != null && (rows.Count == 0 || cursor != $"{offset}.{revision}"))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Cursor);
        var items = rows.Take(limit).Select(v =>
            new FileMetadataDto(v.File, v.Version, v.Name, v.Number, v.Type)).ToArray();
        return new FileChoicesDto(items, rows.Count > limit ? $"{(long)offset + limit}.{revision}" : null);
    }

    public virtual async Task<VersionGrantListDto> ListAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, "File.VersionGrant.List");
        var ranges = Management(decision, fileId, versionId);
        if (!await grants.ExistsAsync(fileId, versionId, false, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var rows = await grants.ListAsync(fileId,
            ranges.Select(m => ((Guid?)versionId, m.Organization, m.Purpose, GrantPrincipal(m.Purpose))), null, ct);
        var items = rows.Select(row => new VersionGrantDto(row.Id, row.RoleId, row.OrganizationId, row.Purpose,
            ranges.Any(m => m.Revoke && m.Organization == row.OrganizationId && m.Purpose == row.Purpose)));
        Audit(decision, fileId, versionId);
        return new VersionGrantListDto(items.ToArray(), ranges.Any(m => m.Create));
    }

    private IEnumerable<(Guid? Version, string Principal, string Purpose, bool Create, bool Revoke)> ServiceManagement(
        JsonElement decision, Guid file)
    {
        foreach (var row in decision.GetProperty("subject").GetProperty("assignments").EnumerateArray())
        {
            if (row.GetProperty("source").GetString() != "global") continue;
            bool Hint(string code) => row.TryGetProperty("previewOperations", out var preview) &&
                preview.EnumerateArray().Any(value => value.GetString() == code);
            foreach (var range in settings.GetSection("File:Authorization:ServiceGrantAdministrators").GetChildren())
            {
                if (range["Scope"] != "global" || range["OrganizationId"] != null || range["Principal"] is not ("online" or "worker") ||
                    !Guid.TryParseExact(range["FileId"], "D", out var f) || file != f ||
                    !Guid.TryParseExact(range["RoleId"], "D", out var r) || r != row.GetProperty("roleId").GetGuid()) continue;
                Guid? version = null;
                if (range["VersionScope"] == "fixed")
                {
                    if (!Guid.TryParseExact(range["VersionId"], "D", out var v) || v == Guid.Empty) continue;
                    version = v;
                }
                else if (range["VersionScope"] != "wholeFile" || range["VersionId"] != null) continue;
                foreach (var purpose in range.GetSection("Purposes").GetChildren())
                    if (purpose.Value == "qa" || range["Principal"] == "online" && purpose.Value is "preview" or "download")
                        yield return (version, range["Principal"]!, purpose.Value, Hint("File.VersionGrant.GrantService"),
                            Hint("File.VersionGrant.RevokeService"));
            }
        }
    }

    [UnitOfWork(true)]
    public virtual async Task GrantServiceAsync(Guid fileId, ServiceGrantInput input, CancellationToken ct)
    {
        var decision = request.Require(fileId, null, "File.VersionGrant.GrantService", input: input);
        if (input.VersionScope != (input.VersionId.HasValue ? "fixed" : "wholeFile") ||
            !ServiceManagement(decision, fileId).Any(m => m.Version == input.VersionId &&
                m.Purpose == input.Purpose && m.Principal == input.Principal) ||
            !await grants.ExistsAsync(fileId, input.VersionId, true, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var actor = decision.GetProperty("subject").GetProperty("subjectId").GetGuid();
        var row = new VersionGrant(ids.Create(), fileId, input.VersionId, input.RoleId, null, input.Purpose, actor, clock.Now, input.Principal);
        var id = await grants.GrantAsync(row, ct);
        Audit(decision, fileId, input.VersionId, id, input.Purpose);
    }

    [UnitOfWork(true)]
    public virtual async Task RevokeServiceAsync(Guid fileId, Guid grantId, CancellationToken ct)
    {
        var decision = request.Require(fileId, null, "File.VersionGrant.RevokeService", grantId);
        if (!await grants.ExistsAsync(fileId, null, true, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var ranges = ServiceManagement(decision, fileId).Select(m => (m.Version, (Guid?)null, m.Purpose, m.Principal));
        var row = (await grants.ListAsync(fileId, ranges, grantId, ct)).SingleOrDefault()
            ?? throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        row.Revoke(decision.GetProperty("subject").GetProperty("subjectId").GetGuid(), clock.Now);
        Audit(decision, fileId, row.VersionId, grantId, row.Purpose);
    }

    [UnitOfWork(true)]
    public virtual Task GrantAllAsync(Guid fileId, WholeGrantInput input, CancellationToken ct) =>
        GrantAsync(fileId, null, input, "File.VersionGrant.GrantAll", ct);

    [UnitOfWork(true)]
    public virtual Task CreateAsync(Guid fileId, Guid versionId, VersionGrantInput input, CancellationToken ct) =>
        GrantAsync(fileId, versionId, input, "File.VersionGrant.Create", ct);

    private async Task GrantAsync(Guid fileId, Guid? versionId, VersionGrantInput input, string operation, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, operation, input: input);
        var ranges = Management(decision, fileId, versionId);
        if (!ranges.Any(m => m.Organization == input.OrganizationId && m.Purpose == input.Purpose) ||
            !await grants.ExistsAsync(fileId, versionId, true, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var candidate = new VersionGrant(ids.Create(), fileId, versionId, input.RoleId, input.OrganizationId,
            input.Purpose, (decision.TryGetProperty("subject", out var subject) ? subject : decision).GetProperty("subjectId").GetGuid(), clock.Now);
        var id = await grants.GrantAsync(candidate, ct);
        Audit(decision, fileId, versionId, id, input.Purpose);
    }

    [UnitOfWork(true)]
    public virtual Task RevokeAllAsync(Guid fileId, Guid grantId, CancellationToken ct) =>
        RevokeGrantAsync(fileId, null, grantId, "File.VersionGrant.RevokeAll", ct);

    [UnitOfWork(true)]
    public virtual Task RevokeAsync(Guid fileId, Guid versionId, Guid grantId, CancellationToken ct) =>
        RevokeGrantAsync(fileId, versionId, grantId, "File.VersionGrant.Revoke", ct);

    private async Task RevokeGrantAsync(Guid fileId, Guid? versionId, Guid grantId, string operation, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, operation, grantId);
        var ranges = Management(decision, fileId, versionId);
        if (!await grants.ExistsAsync(fileId, versionId, true, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var row = (await grants.ListAsync(fileId,
            ranges.Select(m => (versionId, m.Organization, m.Purpose, GrantPrincipal(m.Purpose))), grantId, ct)).SingleOrDefault()
            ?? throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        row.Revoke((decision.TryGetProperty("subject", out var subject) ? subject : decision).GetProperty("subjectId").GetGuid(), clock.Now);
        Audit(decision, fileId, versionId, grantId, row.Purpose);
    }

    private static string GrantPrincipal(string purpose) => purpose == "index" ? "index" : "user";

    private static GrantSourceDto Source(VersionGrant row, bool revoke) =>
        new GrantSourceDto(row.Id, row.RoleId, row.OrganizationId, row.Purpose, revoke, row.Principal, row.VersionScope);

    private bool CanInspect(JsonElement decision, Guid file, Guid version, string? purpose)
    {
        foreach (var row in decision.GetProperty("subject").GetProperty("assignments").EnumerateArray())
        {
            if (row.GetProperty("organizationId").ValueKind != JsonValueKind.Null ||
                purpose == null && (!row.TryGetProperty("previewOperations", out var hints) ||
                    !hints.EnumerateArray().Any(x => x.GetString() == "File.VersionGrant.Remaining"))) continue;
            foreach (var range in settings.GetSection("File:Authorization:GrantInspectors").GetChildren())
            {
                if (range["Scope"] != "global" || range["OrganizationId"] != null || range["AllOrganizations"] != "true" ||
                    !Guid.TryParse(range["RoleId"], out var role) || role != row.GetProperty("roleId").GetGuid() ||
                    !Guid.TryParse(range["FileId"], out var f) || f != file ||
                    !Guid.TryParse(range["VersionId"], out var v) || v != version) continue;
                if (range.GetSection("Purposes").GetChildren().Any(p =>
                    p.Value is "qa" or "preview" or "download" && (purpose == null || purpose == p.Value))) return true;
            }
        }
        return false;
    }

    public virtual async Task<GrantSourcesDto> SourcesAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, "File.VersionGrant.Sources");
        var scopes = new List<(Guid? Version, Guid? Organization, string Purpose, string Principal, bool Revoke)>();
        var actions = new HashSet<string>();
        foreach (var version in new Guid?[] { versionId, null })
        {
            var ranges = Management(decision, fileId, version, optional: true);
            if (!version.HasValue && ranges.Any(m => m.Create)) actions.Add("GrantAll");
            scopes.AddRange(ranges.Select(m => (version, m.Organization, m.Purpose, GrantPrincipal(m.Purpose), !version.HasValue && m.Revoke)));
        }
        foreach (var range in ServiceManagement(decision, fileId).Where(x => x.Version == null || x.Version == versionId))
        {
            if (range.Create) actions.Add(range.Version.HasValue ? "GrantServiceFixed" : "GrantServiceAll");
            scopes.Add((range.Version, null, range.Purpose, range.Principal, range.Revoke));
        }
        if (CanInspect(decision, fileId, versionId, null)) actions.Add("Remaining");
        if (scopes.Count == 0 && actions.Count == 0 || !await grants.ExistsAsync(fileId, versionId, false, ct))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var rows = await grants.ListAsync(fileId, scopes.Select(m => (m.Version, m.Organization, m.Purpose, m.Principal)), null, ct);
        var items = rows.Select(row => Source(row, scopes.Any(m => m.Revoke && m.Version == row.VersionId &&
            m.Principal == row.Principal && m.Organization == row.OrganizationId && m.Purpose == row.Purpose)));
        Audit(decision, fileId, versionId);
        return new GrantSourcesDto(items.ToArray(), actions.ToArray());
    }

    [UnitOfWork(true, System.Data.IsolationLevel.RepeatableRead)]
    public virtual async Task<RemainingAccessDto> RemainingAsync(Guid fileId, Guid versionId, InspectGrantInput input, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, "File.VersionGrant.Remaining", input: input);
        if (!CanInspect(decision, fileId, versionId, input.Purpose) ||
            !await grants.ExistsAsync(fileId, versionId, false, ct)) throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        var assignments = decision.GetProperty("inspectedAssignments").EnumerateArray().Select(Assignment).ToArray();
        var matches = await grants.MatchAsync(fileId, versionId, assignments.Select(a => (a.RoleId, a.OrganizationId)),
            input.Purpose, "user", ct);
        var sources = matches.Where(row => row.Allows(fileId, versionId, input.Purpose, assignments)).Select(row => Source(row, false));
        Audit(decision, fileId, versionId, purpose: input.Purpose);
        return new RemainingAccessDto(sources.ToArray());
    }

    public virtual Task PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        CheckAsync(fileId, versionId, "File.Eligibility.Preview", ct);

    public virtual Task DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        CheckAsync(fileId, versionId, "File.Eligibility.Download", ct);

    public virtual Task QaAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        CheckAsync(fileId, versionId, "File.Eligibility.Qa", ct);

    public virtual Task IndexAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        CheckAsync(fileId, versionId, "File.Eligibility.Index", ct);

    private async Task CheckAsync(Guid file, Guid version, string operation, CancellationToken ct)
    {
        var decision = request.Require(file, version, operation);
        var assignments = decision.GetProperty("assignments").EnumerateArray().Select(Assignment).ToArray();
        if (assignments.Length != 0 && await grants.ExistsAsync(file, version, false, ct))
        {
            var purpose = assignments[0].Purpose;
            var matches = await grants.MatchAsync(file, version, assignments.Select(a => (a.RoleId, a.OrganizationId)),
                purpose, GrantPrincipal(purpose), ct);
            if (matches.Any(row => row.Allows(file, version, purpose, assignments)))
            {
                Audit(decision, file, version, purpose: purpose);
                return;
            }
        }
        throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
    }
}
