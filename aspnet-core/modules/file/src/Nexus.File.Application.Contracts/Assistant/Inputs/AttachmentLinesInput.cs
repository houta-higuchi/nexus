using Nexus.File.Errors;
using System.Text.Json;

namespace Nexus.File.Assistant;

public sealed class AttachmentLinesInput
{
    public Guid FileId { get { return field; } }
    public Guid VersionId { get { return field; } }
    public int First { get { return field; } }
    public int Last { get { return field; } }

    public AttachmentLinesInput(Guid fileId, Guid versionId, int first, int last)
    {
        FileId = fileId;
        VersionId = versionId;
        First = first;
        Last = last;
    }

    public void Require(JsonElement call)
    {
        if (FileId == Guid.Empty || VersionId == Guid.Empty || First < 1 || Last < First || Last - First >= 100 ||
            call.GetProperty("fileId").GetGuid() != FileId || call.GetProperty("versionId").GetGuid() != VersionId ||
            call.GetProperty("first").GetInt32() != First || call.GetProperty("last").GetInt32() != Last)
            throw new AssistantFileFailure(AssistantFileErrorCodes.Request);
    }
}
