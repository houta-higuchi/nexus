namespace Nexus.File.Recognition;

public sealed class SchemeTarget
{
    private readonly Guid _tagId;
    private readonly long _revision;
    private readonly TagRecognitionDefinition _definition;

    public SchemeTarget(
        Guid tagId,
        long revision,
        TagRecognitionDefinition definition)
    {
        _tagId = tagId;
        _revision = revision;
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

    public TagRecognitionDefinition Definition
    {
        get { return _definition; }
    }
}
