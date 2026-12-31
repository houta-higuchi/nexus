namespace Nexus.Iam.Manifests;

public sealed class RevisionDto
{
    private readonly string _revision;
    private readonly string _moduleVersion;

    public RevisionDto(string revision, string moduleVersion)
    {
        _revision = revision;
        _moduleVersion = moduleVersion;
    }

    public string Revision
    {
        get { return _revision; }
    }

    public string ModuleVersion
    {
        get { return _moduleVersion; }
    }
}
