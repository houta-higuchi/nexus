namespace Nexus.Iam.Pagination;

public sealed class PageResultDto<T>
{
    private readonly int _total;
    private readonly IReadOnlyList<T> _items;

    public PageResultDto(int total, IReadOnlyList<T> items)
    {
        _total = total;
        _items = items;
    }

    public int Total
    {
        get { return _total; }
    }

    public IReadOnlyList<T> Items
    {
        get { return _items; }
    }
}
