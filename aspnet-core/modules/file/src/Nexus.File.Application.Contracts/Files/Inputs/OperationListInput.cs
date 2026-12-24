using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Files;

public sealed class OperationListInput : PageInput
{
    private Guid? _fileId;
    private string? _operation;

    public OperationListInput()
    {
    }

    public Guid? FileId
    {
        get { return _fileId; }
        set { _fileId = value; }
    }

    public string? Operation
    {
        get { return _operation; }
        set { _operation = value; }
    }
}
