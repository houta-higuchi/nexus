using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FileChoiceInput
{
    private Guid fileId;
    private Guid versionId;
    private string selection = null!;

    public required Guid FileId { get { return fileId; } init { fileId = value; } }
    public required Guid VersionId { get { return versionId; } init { versionId = value; } }
    public required string Selection { get { return selection; } init { selection = value; } }
}
