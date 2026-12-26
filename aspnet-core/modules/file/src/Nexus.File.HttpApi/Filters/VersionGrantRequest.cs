using System.Text.Json;
using Nexus.File.VersionGrants;
using Volo.Abp.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class VersionGrantRequest : IVersionGrantRequest
{
    private readonly IHttpContextAccessor accessor;

    public VersionGrantRequest(IHttpContextAccessor accessor)
    {
        this.accessor = accessor;
    }

    internal static string Operation(string method) => method switch
    {
        "LaunchAsync" or "CurrentAsync" or "VersionsAsync" => "File.Qa." + method[..^5],
        "GrantServiceAsync" or "RevokeServiceAsync" or
                "SourcesAsync" or "RemainingAsync" or "RevokeAllAsync" or "GrantAllAsync" or "CreateAsync" or "ListAsync" or "RevokeAsync" => "File.VersionGrant." + method[..^5],
        "PreviewAsync" or "DownloadAsync" or "QaAsync" or "IndexAsync" => "File.Eligibility." + method[..^5],
        _ => throw new AbpAuthorizationException()
    };

    public (JsonElement Site, JsonElement Eligibility) Selection(Guid? fileId, string operation, object? input)
    {
        var ctx = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!ctx.Items.Remove(typeof(VersionGrantRequest), out var entry) || entry is not JsonElement decision ||
            !ctx.Items.Remove(typeof(FileChoicesDto), out var proof) || proof is not JsonElement eligibility ||
            decision.GetProperty("entry").GetProperty("operation").GetString() != operation ||
            fileId.HasValue && (!Guid.TryParse(ctx.Request.RouteValues["fileId"]?.ToString(), out var file) || fileId != file) ||
            !ReferenceEquals(input, ctx.Items[typeof(VersionGrantInput)])) throw new AbpAuthorizationException();
        if (operation == "File.Qa.Launch") ctx.Items[typeof(IFileLauncher)] = input;
        return (decision, eligibility);
    }

    public JsonElement Require(Guid fileId, Guid? versionId, string operation, Guid? grantId = null, object? input = null)
    {
        var ctx = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!ctx.Items.Remove(typeof(VersionGrantRequest), out var entry) || entry is not JsonElement decision ||
            (decision.TryGetProperty("entry", out var api) ? api : decision).GetProperty("operation").GetString() != operation ||
            !Guid.TryParse(ctx.Request.RouteValues["fileId"]?.ToString(), out var file) || fileId != file ||
            versionId.HasValue && (!Guid.TryParse(ctx.Request.RouteValues["versionId"]?.ToString(), out var version) || versionId != version) ||
            grantId.HasValue && (!Guid.TryParse(ctx.Request.RouteValues["grantId"]?.ToString(), out var id) || id != grantId) ||
            !ReferenceEquals(input, ctx.Items[typeof(VersionGrantInput)])) throw new AbpAuthorizationException();
        return decision;
    }
}
