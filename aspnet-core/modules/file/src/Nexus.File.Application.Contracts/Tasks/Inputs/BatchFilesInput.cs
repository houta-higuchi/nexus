namespace Nexus.File.Tasks;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class BatchFilesInput
{
    private Tags.TagInput[]? _tags;
    private string _operation = null!;
    private Files.FileListInput? _matching;
    private Guid[]? _fileIds;
    private Guid? _fromDirectoryId;
    private Guid? _directoryId;

    public BatchFilesInput()
    {
    }

    public string Operation
    {
        get { return _operation; }
        set { _operation = value; }
    }

    public Guid[]? FileIds
    {
        get { return _fileIds; }
        set { _fileIds = value; }
    }

    public Guid? FromDirectoryId
    {
        get { return _fromDirectoryId; }
        set { _fromDirectoryId = value; }
    }

    public Guid? DirectoryId
    {
        get { return _directoryId; }
        set { _directoryId = value; }
    }

    public Files.FileListInput? Matching
    {
        get { return _matching; }
        set { _matching = value; }
    }

    public Tags.TagInput[]? Tags
    {
        get { return _tags; }
        set { _tags = value; }
    }
}
