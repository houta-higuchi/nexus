namespace Nexus.File.FileReads;

public sealed class SourceRevisionDto
{
    private readonly long revision;
    private readonly string authorizationVersion;

    public SourceRevisionDto(long revision, string authorizationVersion)
    {
        this.revision = revision;
        this.authorizationVersion = authorizationVersion;
    }

    public long Revision { get { return revision; } }
    public string AuthorizationVersion { get { return authorizationVersion; } }
}
