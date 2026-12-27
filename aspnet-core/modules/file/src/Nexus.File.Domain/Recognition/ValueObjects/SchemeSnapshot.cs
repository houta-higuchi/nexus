namespace Nexus.File.Recognition;

public sealed class SchemeSnapshot
{
    private readonly long _revision;
    private readonly FilenameScheme _scheme;
    private readonly IReadOnlyList<SchemeTarget> _targets;

    public SchemeSnapshot(
        long revision,
        FilenameScheme scheme,
        IReadOnlyList<SchemeTarget> targets)
    {
        _revision = revision;
        _scheme = scheme;
        _targets = Array.AsReadOnly(targets.ToArray());
    }

    public long Revision
    {
        get { return _revision; }
    }

    public FilenameScheme Scheme
    {
        get { return _scheme; }
    }

    public IReadOnlyList<SchemeTarget> Targets
    {
        get { return _targets; }
    }
}
