using Nexus.Application.Contracts.Pagination;

namespace Nexus.Sample.IntegrationTests.Products;

public sealed class GetProductListInput : PageInput
{
    private string? _prefix;

    public GetProductListInput()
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
