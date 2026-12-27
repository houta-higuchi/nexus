using Nexus.File.Errors;
using Volo.Abp.Content;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nexus.File.VersionGrants;
using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public class IndexReadAppService : ApplicationService, IIndexReadAppService
{
    private readonly IVersionGrantRepository grants;
    private readonly IIndexReadRequest request;
    private readonly FileVersionReader reader;
    private readonly ILogger<IndexReadAppService> log;

    public IndexReadAppService(IVersionGrantRepository grants, IIndexReadRequest request, FileVersionReader reader,
        ILogger<IndexReadAppService> log)
    {
        this.grants = grants;
        this.request = request;
        this.reader = reader;
        this.log = log;
    }

    public virtual async Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        await RequireAsync(fileId, versionId, "FileRead.IndexMetadata", ct);
        return await reader.MetadataAsync(fileId, versionId, ct);
    }

    private async Task RequireAsync(Guid file, Guid version, string operation, CancellationToken ct)
    {
        var decision = request.Require(file, version, operation);
        var subject = decision.GetProperty("subject");
        var roles = subject.GetProperty("assignments").EnumerateArray()
            .Select(row => (row.GetProperty("roleId").GetGuid(), (Guid?)null));
        var matches = await grants.MatchAsync(file, version, roles, "index", "index", ct);
        if (matches.Count != 0)
        {
            log.LogInformation("Index grant {Actor} {Operation} {FileId} {VersionId} {GrantId} {DecisionId}",
                subject.GetProperty("subjectId").GetGuid(), operation, file, version, matches[0].Id,
                decision.GetProperty("decisionId").GetString());
            return;
        }
        throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
    }

    public virtual async Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        await RequireAsync(fileId, versionId, "FileRead.IndexContent", ct);
        return await reader.OpenAsync(fileId, versionId, ct);
    }
}
