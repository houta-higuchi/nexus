using Nexus.File.Errors;
using System.Data;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nexus.File.VersionGrants;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;
using Volo.Abp.Uow;

namespace Nexus.File.FileReads;

public class FileReadAppService : ApplicationService, IFileReadAppService
{
    private readonly IFileReadRequest request;
    private readonly IVersionGrantRepository grants;
    private readonly FileVersionReader reader;
    private readonly ILogger<FileReadAppService> log;

    public FileReadAppService(IFileReadRequest request, IVersionGrantRepository grants,
        FileVersionReader reader, ILogger<FileReadAppService> log)
    {
        this.request = request;
        this.grants = grants;
        this.reader = reader;
        this.log = log;
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<IRemoteStreamContent> DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        await AuthorizeAsync(fileId, versionId, false, "FileRead.Download", ["fileName", "content"], ct);
        return await reader.OpenAsync(fileId, versionId, ct, attachment: true);
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<FileMetadataDto> CurrentAsync(Guid fileId, CancellationToken ct)
    {
        // Resolve again in the same read snapshot as the grants and metadata. A changed pointer cannot use the old decision.
        var version = await reader.CurrentIdAsync(fileId, ct);
        await AuthorizeAsync(fileId, version, true, "FileRead.Current",
            ["fileId", "versionId", "fileName", "version", "type"], ct);
        return await reader.MetadataAsync(fileId, version, ct);
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual Task CheckAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct) =>
        AuthorizeAsync(fileId, versionId, requireCurrent, "FileRead.Check", [], ct);

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct)
    {
        await AuthorizeAsync(fileId, versionId, requireCurrent, "FileRead.Metadata",
            ["fileId", "versionId", "fileName", "version", "type"], ct);
        return await reader.MetadataAsync(fileId, versionId, ct);
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct)
    {
        await AuthorizeAsync(fileId, versionId, requireCurrent, "FileRead.Content", ["content"], ct);
        return await reader.OpenAsync(fileId, versionId, ct);
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<PreviewLinesDto> LinesAsync(Guid fileId, Guid versionId, LineRangeInput input, CancellationToken ct)
    {
        await AuthorizeAsync(fileId, versionId, false, "FileRead.Lines", ["lines"], ct, input);
        return await reader.LinesAsync(fileId, versionId, input, ct);
    }

    [UnitOfWork(true, IsolationLevel.RepeatableRead)]
    public virtual async Task<byte[]> PageAsync(Guid fileId, Guid versionId, PageInput input, CancellationToken ct)
    {
        await AuthorizeAsync(fileId, versionId, false, "FileRead.Page", ["pageImage"], ct, page: input);
        return await reader.PageAsync(fileId, versionId, input.Page, ct);
    }

    private async Task AuthorizeAsync(Guid file, Guid version, bool current, string operation, string[] fields, CancellationToken ct,
        LineRangeInput? range = null, PageInput? page = null)
    {
        var decision = request.Require(file, version, current, operation);
        var call = decision.GetProperty("call");
        var purpose = call.GetProperty("purpose").GetString()!;
        if (operation == "FileRead.Download" && (purpose != "download" || decision.GetProperty("mode").GetString() != "delegated"))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Denied);
        if (operation == "FileRead.Page" && (page == null || purpose != "preview" ||
            call.GetProperty("page").GetInt32() != page.Page || decision.GetProperty("mode").GetString() != "delegated"))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Denied);
        if (range != null && (purpose != "preview" || call.GetProperty("first").GetInt32() != range.First ||
            call.GetProperty("last").GetInt32() != range.Last || decision.GetProperty("mode").GetString() != "delegated"))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Denied);
        var matches = new HashSet<Guid>();
        var subject = decision.GetProperty("subject");
        var service = decision.GetProperty("service");
        if (current && await reader.CurrentIdAsync(file, ct) != version ||
            !await grants.ExistsAsync(file, version, false, ct) ||
            !await AllowsAsync(subject, "user") || !await AllowsAsync(service, decision.GetProperty("mode").GetString() == "onBehalfTask" ? "worker" : "online"))
            throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        log.LogInformation("File authorized {Purpose} {Operation} {FileId} {VersionId} actor {Actor} machine {Machine} grants {GrantIds} chain {ChainId} decision {DecisionId} call {CallId}",
            purpose, operation, file, version, subject.GetProperty("subjectId").GetGuid(), service.GetProperty("subjectId").GetGuid(),
            string.Join(",", matches), decision.GetProperty("chainId").GetString(), decision.GetProperty("decisionId").GetString(),
            decision.GetProperty("call").GetProperty("callId").GetGuid());

        async Task<bool> AllowsAsync(JsonElement party, string principal)
        {
            var required = fields.ToHashSet(StringComparer.Ordinal);
            var assignments = party.GetProperty("assignments").EnumerateArray().Select(row =>
                (Row: row, Key: (row.GetProperty("roleId").GetGuid(), row.GetProperty("organizationId").Deserialize<Guid?>()))).ToArray();
            var items = await grants.MatchAsync(file, version, assignments.Select(a => a.Key), purpose, principal, ct);
            if (items.Count == 0) return false;
            matches.UnionWith(items.Select(x => x.Id));
            var allowed = items.Select(x => (x.RoleId, x.OrganizationId)).ToHashSet();
            foreach (var (row, key) in assignments)
            {
                if (!allowed.Contains(key)) continue;
                foreach (var field in row.GetProperty("fields").EnumerateObject())
                    if (field.Value.GetProperty("read").GetString() == "plain") required.Remove(field.Name);
            }
            return required.Count == 0;
        }
    }
}
