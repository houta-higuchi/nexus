namespace Nexus.File.Storage;

public sealed class StorageStatusInput
{
    private string? _status;

    public StorageStatusInput()
    {
    }

    public string? Status
    {
        get { return _status; }
        set { _status = value; }
    }
}
