using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FileSelectionInput
{
    private Guid requestId;
    private FileChoiceInput[] items = null!;

    public required Guid RequestId { get { return requestId; } init { requestId = value; } }
    public required FileChoiceInput[] Items { get { return items; } init { items = value; } }
}
