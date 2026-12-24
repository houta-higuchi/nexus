namespace Nexus.File.Tasks;

public sealed class BatchProgress
{
    private readonly Guid? _cursor;
    private readonly long _processed;
    private readonly long _failed;
    private readonly bool _retrying;

    public BatchProgress(Guid? cursor, long processed, long failed, bool retrying)
    {
        _cursor = cursor;
        _processed = processed;
        _failed = failed;
        _retrying = retrying;
    }

    public Guid? Cursor
    {
        get { return _cursor; }
    }

    public long Processed
    {
        get { return _processed; }
    }

    public long Failed
    {
        get { return _failed; }
    }

    public bool Retrying
    {
        get { return _retrying; }
    }
}
