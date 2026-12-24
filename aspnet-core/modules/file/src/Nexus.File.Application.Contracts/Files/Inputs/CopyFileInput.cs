using System.Text.Json.Serialization;
using Nexus.File.Tags;

namespace Nexus.File.Files;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CopyFileInput
{
    private readonly Guid _directoryId;
    private readonly TagInput[]? _tags;

    public CopyFileInput(Guid directoryId, TagInput[]? tags)
    {
        _directoryId = directoryId;
        _tags = tags;
    }

    public Guid DirectoryId
    {
        get { return _directoryId; }
    }

    public TagInput[]? Tags
    {
        get { return _tags; }
    }
}
