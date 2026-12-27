namespace Nexus.File.Recognition;

public sealed class FilenameFieldDto
{
    private readonly Guid _tagId;
    private readonly string? _value;
    private readonly int? _offset;
    private readonly string _reason;

    public FilenameFieldDto(
        Guid tagId,
        string? value,
        int? offset,
        string reason)
    {
        _tagId = tagId;
        _value = value;
        _offset = offset;
        _reason = reason;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public string? Value
    {
        get { return _value; }
    }

    public int? Offset
    {
        get { return _offset; }
    }

    public string Reason
    {
        get { return _reason; }
    }
}
