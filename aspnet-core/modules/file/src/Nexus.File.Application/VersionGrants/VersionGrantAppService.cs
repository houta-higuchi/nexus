using System.Text.Json;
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
    private readonly IVersionGrantRepository grants;
    private readonly IVersionGrantRequest request;
    private readonly IConfiguration settings;
    private readonly IClock clock;
    private readonly IGuidGenerator ids;
    private readonly ILogger<VersionGrantAppService> log;
    private readonly ICorrelationIdProvider correlations;

    public VersionGrantAppService(IVersionGrantRepository grants, IVersionGrantRequest request, IConfiguration settings,
        IGuidGenerator ids, IClock clock, ILogger<VersionGrantAppService> log, ICorrelationIdProvider correlations)
    {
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
        JsonElement decision, Guid file, Guid? version)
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
        if (matches.Count == 0) throw new VersionGrantFailure(404);
        return matches;
    }

    private void Audit(JsonElement decision, Guid file, Guid? version, Guid? grantId = null, string? purpose = null)
    {
        log.LogInformation("Version grant {Operation} actor {Actor} file {FileId} version {VersionId} purpose {Purpose} grant {GrantId} decision {DecisionId} correlation {CorrelationId}",
            (decision.TryGetProperty("entry", out var api) ? api : decision).GetProperty("operation").GetString(),
            (decision.TryGetProperty("subject", out var subject) ? subject : decision).GetProperty("subjectId").GetGuid(), file, version,
            purpose, grantId, decision.GetProperty("decisionId").GetString(), correlations.Get());
    }

    public virtual async Task<VersionGrantListDto> ListAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, "File.VersionGrant.List");
        var ranges = Management(decision, fileId, versionId);
        if (!await grants.ExistsAsync(fileId, versionId, false, ct)) throw new VersionGrantFailure(404);
        var items = new List<VersionGrantDto>();
        foreach (var group in ranges.GroupBy(m => m.Organization))
        {
            var purposes = group.Select(m => m.Purpose).Distinct().ToArray();
            foreach (var row in await grants.ListAsync(fileId, versionId, group.Key, purposes, null, ct))
                items.Add(new VersionGrantDto(row.Id, row.RoleId, row.OrganizationId, row.Purpose,
                    group.Any(m => m.Revoke && m.Purpose == row.Purpose)));
        }
        Audit(decision, fileId, versionId);
        return new VersionGrantListDto(items.ToArray(), ranges.Any(m => m.Create));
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
            !await grants.ExistsAsync(fileId, versionId, true, ct)) throw new VersionGrantFailure(404);
        var candidate = new VersionGrant(ids.Create(), fileId, versionId, input.RoleId, input.OrganizationId,
            input.Purpose, (decision.TryGetProperty("subject", out var subject) ? subject : decision).GetProperty("subjectId").GetGuid(), clock.Now);
        var id = await grants.GrantAsync(candidate, ct);
        Audit(decision, fileId, versionId, id, input.Purpose);
    }

    [UnitOfWork(true)]
    public virtual async Task RevokeAsync(Guid fileId, Guid versionId, Guid grantId, CancellationToken ct)
    {
        var decision = request.Require(fileId, versionId, "File.VersionGrant.Revoke", grantId);
        var ranges = Management(decision, fileId, versionId);
        if (!await grants.ExistsAsync(fileId, versionId, true, ct)) throw new VersionGrantFailure(404);
        foreach (var group in ranges.GroupBy(m => m.Organization))
        {
            var purposes = group.Select(m => m.Purpose).Distinct().ToArray();
            var row = (await grants.ListAsync(fileId, versionId, group.Key, purposes, grantId, ct)).SingleOrDefault();
            if (row == null) continue;
            row.Revoke(decision.GetProperty("subjectId").GetGuid(), clock.Now);
            Audit(decision, fileId, versionId, grantId, row.Purpose);
            return;
        }
        throw new VersionGrantFailure(404);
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
        if (await grants.ExistsAsync(file, version, false, ct))
            foreach (var assignment in decision.GetProperty("assignments").EnumerateArray().Select(Assignment))
                if (await grants.AllowsAsync(file, version, assignment, ct))
                {
                    Audit(decision, file, version, purpose: assignment.Purpose);
                    return;
                }
        throw new VersionGrantFailure(404);
    }
}
