namespace Nexus.Iam.Pagination;

public sealed class PageResult<T>
{
    private readonly int _total;
    private readonly IReadOnlyList<T> _items;

    public PageResult(int total, IReadOnlyList<T> items)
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
