namespace Nexus.File.Archives;

public sealed class ArchivePlan
{
    private readonly Guid _fileId;
    private readonly long _tagRevision;
    private readonly Guid _ruleId;
    private readonly long _revision;
    private readonly ArchiveMatch _match;

    public ArchivePlan(Guid fileId, long tagRevision, Guid ruleId, long revision, ArchiveMatch match)
    {
        _fileId = fileId;
        _tagRevision = tagRevision;
        _ruleId = ruleId;
        _revision = revision;
        _match = match;
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public long TagRevision
    {
        get { return _tagRevision; }
    }

    public Guid RuleId
    {
        get { return _ruleId; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public ArchiveMatch Match
    {
        get { return _match; }
    }
}
