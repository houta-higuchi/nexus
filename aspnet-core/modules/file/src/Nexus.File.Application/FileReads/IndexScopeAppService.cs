using Nexus.File.Errors;
using Microsoft.Extensions.Configuration;
using System.Text.Json;
using Nexus.File.VersionGrants;
using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public class IndexScopeAppService : ApplicationService, IIndexScopeAppService
{
    private readonly ISourceRepository sources;
    private readonly IIndexReadRequest request;
    private readonly IConfiguration settings;

    public IndexScopeAppService(ISourceRepository sources, IIndexReadRequest request, IConfiguration settings)
    {
        this.sources = sources;
        this.request = request;
        this.settings = settings;
    }

    public virtual Task<SourceRevisionDto> RevisionAsync(Guid scopeId, CancellationToken ct) =>
        ReadAsync(scopeId, request.RequireScope(scopeId, "FileRead.Revision"), ct);

    private async Task<SourceRevisionDto> ReadAsync(Guid scope, JsonElement decision, CancellationToken ct)
    {
        var client = decision.GetProperty("subject").GetProperty("clientId").GetString()!;
        if (settings["File:Source:Tenant"] is not { Length: > 0 } tenant ||
            await sources.RevisionAsync(tenant, scope, client, ct) is not long revision)
            throw new VersionGrantFailure(VersionGrantErrorCodes.Hidden);
        return new SourceRevisionDto(revision, decision.GetProperty("authorizationVersion").GetString()!);
    }

    public virtual async Task<SourcePageDto> MembersAsync(Guid scopeId, SourcePageInput input, CancellationToken ct)
    {
        var decision = request.RequireScope(scopeId, "FileRead.Members");
        var actual = await ReadAsync(scopeId, decision, ct);
        void Check(SourceRevisionDto value)
        {
            if (input.Expected.Revision != value.Revision || input.Expected.AuthorizationVersion != value.AuthorizationVersion)
                throw new VersionGrantFailure(VersionGrantErrorCodes.Revision);
        }
        Check(actual);
        var subject = decision.GetProperty("subject");
        var assignments = subject.GetProperty("assignments").EnumerateArray().ToArray();
        var roles = assignments.Select(r => r.GetProperty("roleId").GetGuid()).ToArray();
        var names = assignments.Where(r => r.GetProperty("fields").GetProperty("name").GetProperty("read").GetString() == "plain")
            .Select(r => r.GetProperty("roleId").GetGuid()).ToArray();
        var binding = JsonSerializer.Serialize(new
        {
            tenant = settings["File:Source:Tenant"], scopeId, actor = subject.GetProperty("subjectId"),
            client = subject.GetProperty("clientId"), actual
        });
        var (page, after) = request.Page(binding, input.Cursor);
        var members = await sources.MembersAsync(roles, names, after, ct);
        Check(await ReadAsync(scopeId, decision, ct));
        var items = members.Take(100).Select(m => new SourceMemberDto(m.FileId, m.Name, m.Type, m.Directories,
            m.Tags, m.Versions, m.Current)).ToArray();
        var next = members.Length > 100 ? request.Next(binding, checked(page + 1), items[^1].FileId) : null;
        return new SourcePageDto(actual, page, items, next, next == null);
    }
}
