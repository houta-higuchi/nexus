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

    private async Task AuthorizeAsync(Guid file, Guid version, bool current, string operation, string[] fields, CancellationToken ct)
    {
        var decision = request.Require(file, version, current, operation);
        var matches = new HashSet<Guid>();
        var subject = decision.GetProperty("subject");
        var service = decision.GetProperty("service");
        if (!await grants.ExistsAsync(file, version, false, ct) ||
            !await AllowsAsync(subject, "user") || !await AllowsAsync(service, decision.GetProperty("mode").GetString() == "onBehalfTask" ? "worker" : "online"))
            throw new VersionGrantFailure(404);
        log.LogInformation("File qa authorized {Operation} {FileId} {VersionId} actor {Actor} machine {Machine} grants {GrantIds} chain {ChainId} decision {DecisionId} call {CallId}",
            operation, file, version, subject.GetProperty("subjectId").GetGuid(), service.GetProperty("subjectId").GetGuid(),
            string.Join(",", matches), decision.GetProperty("chainId").GetString(), decision.GetProperty("decisionId").GetString(),
            decision.GetProperty("call").GetProperty("callId").GetGuid());

        async Task<bool> AllowsAsync(JsonElement party, string principal)
        {
            var found = false;
            var required = fields.ToHashSet(StringComparer.Ordinal);
            foreach (var row in party.GetProperty("assignments").EnumerateArray())
            {
                var items = await grants.MatchAsync(file, version, row.GetProperty("roleId").GetGuid(),
                    row.GetProperty("organizationId").Deserialize<Guid?>(), "qa", principal, ct);
                if (items.Count == 0) continue;
                found = true;
                matches.UnionWith(items.Select(x => x.Id));
                foreach (var field in row.GetProperty("fields").EnumerateObject())
                    if (field.Value.GetProperty("read").GetString() == "plain") required.Remove(field.Name);
            }
            return found && required.Count == 0;
        }
    }
}
