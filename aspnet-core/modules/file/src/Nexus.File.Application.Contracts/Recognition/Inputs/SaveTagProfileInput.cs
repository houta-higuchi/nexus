using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SaveTagProfileInput
{
    private readonly long _revision;
    private readonly TagDefinitionDto _definition;

    public SaveTagProfileInput(
        long revision,
        TagDefinitionDto definition)
    {
        _revision = revision;
        _definition = definition;
    }

    public long Revision
    {
        get { return _revision; }
    }

    public TagDefinitionDto Definition
    {
        get { return _definition; }
    }
}
