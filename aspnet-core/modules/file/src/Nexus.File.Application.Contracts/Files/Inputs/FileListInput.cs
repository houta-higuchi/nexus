using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Files;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class FileListInput : PageInput
{
    private Guid? _directoryId;
    private bool _unfiled;

    public FileListInput()
    {
    }

    public Guid? DirectoryId
    {
        get { return _directoryId; }
        set { _directoryId = value; }
    }

    public bool Unfiled
    {
        get { return _unfiled; }
        set { _unfiled = value; }
    }
}
