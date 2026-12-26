namespace Nexus.File.VersionGrants;

public sealed class RemainingAccessDto
{
    private readonly GrantSourceDto[] sources;

    public RemainingAccessDto(GrantSourceDto[] sources)
    {
        this.sources = sources;
    }

    public GrantSourceDto[] Sources { get { return sources; } }
    public bool Allowed { get { return sources.Length > 0; } }
}
