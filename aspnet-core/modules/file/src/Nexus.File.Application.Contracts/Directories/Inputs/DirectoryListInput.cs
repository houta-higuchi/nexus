using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Directories;

public sealed class DirectoryListInput : PageInput
{
    private Guid? _parentId;

    public DirectoryListInput()
    {
    }

    public Guid? ParentId
    {
        get { return _parentId; }
        set { _parentId = value; }
    }
}
