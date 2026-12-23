using System.ComponentModel.DataAnnotations;

namespace Nexus.Application.Contracts.Pagination;

public class PageInput : IValidatableObject
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private int _page;
    private int _pageSize;
    private string? _sorting;

    public PageInput()
    {
        _page = DefaultPage;
        _pageSize = DefaultPageSize;
    }

    public int Page
    {
        get { return _page; }
        set { _page = value; }
    }

    public int PageSize
    {
        get { return _pageSize; }
        set { _pageSize = value; }
    }

    public string? Sorting
    {
        get { return _sorting; }
        set { _sorting = value; }
    }

    protected virtual IReadOnlyList<string> AllowedSortings
    {
        get { return Array.Empty<string>(); }
    }

    public static bool IsValidPage(int page, int pageSize) =>
        pageSize is >= 1 and <= MaxPageSize && page >= 1 && page <= int.MaxValue / pageSize;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!IsValidPage(Page, PageSize))
            yield return new ValidationResult(
                $"页码须为正数，每页 1 至 {MaxPageSize} 项，页码与页大小的乘积不能超过 {int.MaxValue}。",
                [nameof(Page), nameof(PageSize)]);

        if (Sorting != null && !AllowedSortings.Contains(Sorting, StringComparer.Ordinal))
            yield return new ValidationResult("不支持该排序方式。", [nameof(Sorting)]);
    }

    public int GetOffset()
    {
        Validator.ValidateObject(this, new ValidationContext(this), validateAllProperties: true);
        return (Page - 1) * PageSize;
    }
}
