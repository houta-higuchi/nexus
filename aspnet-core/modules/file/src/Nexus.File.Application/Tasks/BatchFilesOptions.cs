namespace Nexus.File.Tasks;

public sealed class BatchFilesOptions
{
    private int _batchSize = 500;

    public BatchFilesOptions()
    {
    }

    public int BatchSize
    {
        get { return _batchSize; }
        set { _batchSize = value; }
    }
}
