using Nexus.Application.Contracts.Pagination;

namespace Nexus.Application.Tests.Labels;

public sealed class LabelListInput : PageInput
{
    private string? _prefix;

    public LabelListInput()
    {
    }

    public string? Prefix
    {
        get { return _prefix; }
        set { _prefix = value; }
    }

    protected override IReadOnlyList<string> AllowedSortings
    {
        get { return ["Name", "Name desc"]; }
    }
}
