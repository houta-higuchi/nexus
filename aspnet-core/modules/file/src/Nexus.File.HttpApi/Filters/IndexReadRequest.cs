using System.Text.Json;
using Nexus.File.FileReads;
using Volo.Abp.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class IndexReadRequest : IIndexReadRequest
{
    private readonly IHttpContextAccessor accessor;

    public IndexReadRequest(IHttpContextAccessor accessor)
    {
        this.accessor = accessor;
    }

    public JsonElement Require(Guid fileId, Guid versionId, string operation)
    {
        var http = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!http.Items.Remove(typeof(IndexReadRequest), out var item) || item is not JsonElement decision ||
            decision.GetProperty("entry").GetProperty("operation").GetString() != operation ||
            !Guid.TryParse(http.Request.RouteValues["fileId"]?.ToString(), out var file) || fileId != file ||
            !Guid.TryParse(http.Request.RouteValues["versionId"]?.ToString(), out var version) || versionId != version)
            throw new AbpAuthorizationException();
        return decision;
    }
}
