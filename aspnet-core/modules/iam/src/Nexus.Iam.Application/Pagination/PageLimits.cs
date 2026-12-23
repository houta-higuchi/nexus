using Nexus.Application.Contracts.Pagination;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Pagination;

internal static class PageLimits
{
    internal const int CatalogPageSize = 50;
    private const int HistoryPageSize = 20;
    private const int MaxRegistrationPage = 40_000_000;

    internal static (int Page, int PageSize) Users(int? page, int? pageSize)
    {
        var size = pageSize ?? PageInput.DefaultPageSize;
        return (RequirePage(page, size), size);
    }

    internal static int Catalog(int? page) => RequirePage(page, CatalogPageSize);

    internal static int Registration(int? page) => RequirePage(page, CatalogPageSize, MaxRegistrationPage);

    internal static int History(int? page) => RequirePage(page, HistoryPageSize);

    private static int RequirePage(int? page, int pageSize, int maximum = int.MaxValue)
    {
        var number = page ?? PageInput.DefaultPage;
        if (number > maximum || !PageInput.IsValidPage(number, pageSize))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        return number;
    }
}
