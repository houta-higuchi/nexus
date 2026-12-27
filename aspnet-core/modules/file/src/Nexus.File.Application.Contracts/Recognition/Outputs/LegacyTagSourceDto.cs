namespace Nexus.File.Recognition;

public sealed class LegacyTagSourceDto
{
    public LegacyTagSourceDto()
    {
    }

    public string Kind
    {
        get { return "Legacy"; }
    }

    public bool IsProtected
    {
        get { return true; }
    }
}
