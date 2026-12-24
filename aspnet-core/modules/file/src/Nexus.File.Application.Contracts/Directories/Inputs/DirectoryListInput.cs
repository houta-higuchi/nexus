using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Directories;

public sealed class DirectoryListInput : PageInput
{
    private Guid? _parentId;
    private string? _name;

    public string? Name
    {
        get { return _name; }
        set { _name = value; }
    }

    public DirectoryListInput()
    {
    }

    public Guid? ParentId
    {
        get { return _parentId; }
        set { _parentId = value; }
    }
}
