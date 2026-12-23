namespace Nexus.Application.Contracts.Pagination;

public sealed class PageResultDto<T>
{
    private readonly long _total;
    private readonly IReadOnlyList<T> _items;

    public PageResultDto(long total, IReadOnlyList<T> items)
    {
        _total = total;
        _items = items;
    }

    public long Total
    {
        get { return _total; }
    }

    public IReadOnlyList<T> Items
    {
        get { return _items; }
    }
}
