namespace Nexus.File.Recognition;

public sealed class SchemePreviewDto
{
    private readonly long _revision;
    private readonly string _reason;
    private readonly IReadOnlyList<FilenameFieldDto> _fields;

    public SchemePreviewDto(
        long revision,
        string reason,
        IReadOnlyList<FilenameFieldDto> fields)
    {
        _revision = revision;
        _reason = reason;
        _fields = fields;
    }

    public long Revision
    {
        get { return _revision; }
    }

    public string Reason
    {
        get { return _reason; }
    }

    public IReadOnlyList<FilenameFieldDto> Fields
    {
        get { return _fields; }
    }
}
