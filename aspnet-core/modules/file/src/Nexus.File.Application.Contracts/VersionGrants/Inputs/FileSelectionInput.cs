using Nexus.File.Errors;
using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FileSelectionInput
{
    private Guid requestId;
    private FileChoiceInput[] items = null!;

    public required Guid RequestId { get { return requestId; } init { requestId = value; } }
    public required FileChoiceInput[] Items { get { return items; } init { items = value; } }

    public FileChoiceInput[] Versions()
    {
        if (Items is not { Length: > 0 }) throw new VersionGrantFailure(VersionGrantErrorCodes.Invalid);
        var seen = new HashSet<(Guid, Guid)>();
        var result = new List<FileChoiceInput>();
        foreach (var item in Items)
        {
            if (item == null || item.FileId == Guid.Empty || item.VersionId == Guid.Empty ||
                item.Selection is not ("current" or "fixed")) throw new VersionGrantFailure(VersionGrantErrorCodes.Invalid);
            if (!seen.Add((item.FileId, item.VersionId))) continue;
            if (result.Count == 10) throw new VersionGrantFailure(VersionGrantErrorCodes.Invalid);
            result.Add(item);
        }
        return result.ToArray();
    }
}
