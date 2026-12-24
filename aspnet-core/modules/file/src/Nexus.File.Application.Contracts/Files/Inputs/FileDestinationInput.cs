namespace Nexus.File.Files;

public sealed class FileDestinationInput
{
    private readonly Guid _directoryId;

    public FileDestinationInput(Guid directoryId)
    {
        _directoryId = directoryId;
    }

    public Guid DirectoryId
    {
        get { return _directoryId; }
    }
}
