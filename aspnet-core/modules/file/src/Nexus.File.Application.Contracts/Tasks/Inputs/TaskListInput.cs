using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Tasks;

public sealed class TaskListInput : PageInput
{
    private string? _type;
    private string? _status;
    private DateTimeOffset? _from;
    private DateTimeOffset? _to;

    public TaskListInput()
    {
    }

    public string? Type
    {
        get { return _type; }
        set { _type = value; }
    }

    public string? Status
    {
        get { return _status; }
        set { _status = value; }
    }

    public DateTimeOffset? From
    {
        get { return _from; }
        set { _from = value; }
    }

    public DateTimeOffset? To
    {
        get { return _to; }
        set { _to = value; }
    }
}
