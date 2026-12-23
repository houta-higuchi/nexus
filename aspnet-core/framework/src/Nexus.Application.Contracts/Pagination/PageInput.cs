using System.ComponentModel.DataAnnotations;
using Nexus.Domain.Shared.Localization;

namespace Nexus.Application.Contracts.Pagination;

public class PageInput : IValidatableObject
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private static readonly ErrorMessages<PageInput> Messages = new ErrorMessages<PageInput>("Localization.Pagination");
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
                Messages.Get("InvalidPage", MaxPageSize, int.MaxValue),
                [nameof(Page), nameof(PageSize)]);

        if (Sorting != null && !AllowedSortings.Contains(Sorting, StringComparer.Ordinal))
            yield return UnsupportedSorting();
    }

    public static ValidationResult UnsupportedSorting()
    {
        return new ValidationResult(Messages.Get("UnsupportedSorting"), [nameof(Sorting)]);
    }

    public int GetOffset()
    {
        Validator.ValidateObject(this, new ValidationContext(this), validateAllProperties: true);
        return (Page - 1) * PageSize;
    }
}
