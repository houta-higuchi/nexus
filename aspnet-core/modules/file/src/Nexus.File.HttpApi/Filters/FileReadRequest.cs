using System.Text.Json;
using Nexus.File.FileReads;
using Volo.Abp.Authorization;

namespace Nexus.File.HttpApi;

internal sealed class FileReadRequest : IFileReadRequest
{
    private readonly IHttpContextAccessor accessor;

    public FileReadRequest(IHttpContextAccessor accessor)
    {
        this.accessor = accessor;
    }

    public JsonElement Require(Guid fileId, Guid versionId, bool requireCurrent, string operation)
    {
        var ctx = accessor.HttpContext ?? throw new AbpAuthorizationException();
        if (!ctx.Items.Remove(typeof(FileReadRequest), out var entry) || entry is not JsonElement decision ||
            decision.GetProperty("entry").GetProperty("operation").GetString() != operation ||
            decision.GetProperty("call").GetProperty("fileId").GetGuid() != fileId ||
            (operation == "FileRead.Current" ? decision.GetProperty("resolvedVersionId") :
                decision.GetProperty("call").GetProperty("versionId")).GetGuid() != versionId ||
            (operation is "FileRead.Lines" or "FileRead.Page" or "FileRead.Download" ? requireCurrent :
                decision.GetProperty("call").GetProperty("requireCurrent").GetBoolean() != requireCurrent))
            throw new AbpAuthorizationException();
        return decision;
    }
}
