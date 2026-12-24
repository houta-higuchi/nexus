namespace Nexus.File.Archives;

public sealed class ArchiveOptions
{
    private int _batchSize = 500;

    public ArchiveOptions()
    {
    }

    public int BatchSize
    {
        get { return _batchSize; }
        set { _batchSize = value; }
    }
}
