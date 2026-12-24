namespace Nexus.File.Archives;

public sealed class ArchiveProgress
{
    private readonly long? _tagRevision;
    private readonly long _revision;
    private readonly Guid? _cursor;
    private readonly long _processed;

    public ArchiveProgress(long revision, Guid? cursor, long processed, long? tagRevision = null)
    {
        _revision = revision;
        _cursor = cursor;
        _processed = processed;
        _tagRevision = tagRevision;
    }

    public long? TagRevision
    {
        get { return _tagRevision; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public Guid? Cursor
    {
        get { return _cursor; }
    }

    public long Processed
    {
        get { return _processed; }
    }
}
