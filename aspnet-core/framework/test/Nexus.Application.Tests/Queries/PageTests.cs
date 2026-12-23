using System.ComponentModel.DataAnnotations;
using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Queries;
using Volo.Abp.Linq;
using Xunit;

namespace Nexus.Application.Tests.Queries;

public class PageTests
{
    public PageTests()
    {
    }

    [Fact]
    public async Task A_filtered_page_preserves_total_and_orders_ties_by_unique_keyAsync()
    {
        var input = new ListInput { PageSize = 1, Sorting = "Name desc" };
        var first = await ReadAsync(input);
        Assert.Equal(3, first.Total);
        Assert.Equal(2, Assert.Single(first.Items));

        input.Page = 2;
        Assert.Equal(3, Assert.Single((await ReadAsync(input)).Items));
        input.Page = 4;
        var empty = await ReadAsync(input);
        Assert.Equal(3, empty.Total);
        Assert.Empty(empty.Items);

        input.Sorting = "Name desc, Id";
        await Assert.ThrowsAsync<ValidationException>(() => ReadAsync(input));
    }

    private static Task<PageResultDto<int>> ReadAsync(ListInput input)
    {
        var source = new[]
        {
            new { Id = 1, Name = "A" },
            new { Id = 3, Name = "B" },
            new { Id = 2, Name = "B" },
            new { Id = 4, Name = "C" }
        };
        return source.AsQueryable().Where(row => row.Id < 4).ToPageAsync(input,
            (rows, sorting) => sorting == "Name desc" ? rows.OrderByDescending(r => r.Name) : rows.OrderBy(r => r.Name),
            row => row.Id, row => row.Id, new AsyncQueryableExecuter([]), default);
    }

    private sealed class ListInput : PageInput
    {
        public ListInput()
        {
        }

        protected override IReadOnlyList<string> AllowedSortings
        {
            get { return ["Name desc"]; }
        }
    }
}
