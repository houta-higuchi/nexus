using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SaveTagProfileInput
{
    private readonly long _revision;
    private readonly SaveTagDefinitionInput _definition;

    public SaveTagProfileInput(
        long revision,
        SaveTagDefinitionInput definition)
    {
        _revision = revision;
        _definition = definition;
    }

    [Range(0, long.MaxValue)]
    public long Revision
    {
        get { return _revision; }
    }

    [Required]
    public SaveTagDefinitionInput Definition
    {
        get { return _definition; }
    }
}
