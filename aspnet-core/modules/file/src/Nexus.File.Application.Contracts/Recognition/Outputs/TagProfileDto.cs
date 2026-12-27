namespace Nexus.File.Recognition;

public sealed class TagProfileDto
{
    private readonly Guid _tagId;
    private readonly long _revision;
    private readonly bool _isEnabled;
    private readonly TagDefinitionDto? _definition;

    public TagProfileDto(
        Guid tagId,
        long revision,
        bool isEnabled,
        TagDefinitionDto? definition)
    {
        _tagId = tagId;
        _revision = revision;
        _isEnabled = isEnabled;
        _definition = definition;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
    }

    public TagDefinitionDto? Definition
    {
        get { return _definition; }
    }
}
