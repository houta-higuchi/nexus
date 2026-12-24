namespace Nexus.File.Tags;

public sealed class MergeProgress
{
    private readonly Guid _targetId;
    private readonly long _processed;

    public MergeProgress(Guid targetId, long processed)
    {
        _targetId = targetId;
        _processed = processed;
    }

    public Guid TargetId
    {
        get { return _targetId; }
    }

    public long Processed
    {
        get { return _processed; }
    }
}
