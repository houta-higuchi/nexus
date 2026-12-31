namespace Nexus.File.Recognition;

public sealed class FilenameField
{
    private readonly Guid _tagId;
    private readonly string? _value;
    private readonly int? _offset;
    private readonly string _reason;

    public FilenameField(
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

    internal bool IsMatched() => _reason == "Matched" && _value != null;

    internal bool IsRejected() => _reason is "InvalidFormat" or "ExcludedValue" or "Ambiguous";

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
