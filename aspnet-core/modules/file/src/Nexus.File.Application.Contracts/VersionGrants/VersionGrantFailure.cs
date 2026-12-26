namespace Nexus.File.VersionGrants;

public sealed class VersionGrantFailure : Exception
{
    private readonly int status;

    public VersionGrantFailure(int status)
    {
        this.status = status;
    }

    public int Status { get { return status; } }
}
