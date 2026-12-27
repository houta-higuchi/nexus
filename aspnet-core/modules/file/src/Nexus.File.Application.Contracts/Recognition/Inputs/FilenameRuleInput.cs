using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.File.Recognition;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FilenameRuleInput
{
    private readonly Guid _tagId;
    private readonly string _pattern;

    public FilenameRuleInput(
        Guid tagId,
        string pattern)
    {
        _tagId = tagId;
        _pattern = pattern;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    [Required, StringLength(SchemeDraftLimits.MaxPatternLength)]
    public string Pattern
    {
        get { return _pattern; }
    }
}
