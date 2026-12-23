using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Globalization;
using Nexus.Application.Contracts.Pagination;
using Xunit;

namespace Nexus.Application.Contracts.Tests.Pagination;

public class PageInputTests
{
    public PageInputTests()
    {
    }

    [Theory]
    [InlineData("en-US", "Page", "Unsupported sorting.")]
    [InlineData("zh-CN", "页码", "不支持该排序方式。")]
    public void Invalid_inputs_use_the_callers_language(string culture, string page, string sorting)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var input = new PageInput { Page = 0, Sorting = "id" };
            var errors = input.Validate(new ValidationContext(input)).ToArray();
            Assert.StartsWith(page, errors[0].ErrorMessage);
            Assert.Equal(sorting, errors[1].ErrorMessage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void Missing_query_values_select_the_first_twenty_items_without_sorting()
    {
        var input = JsonSerializer.Deserialize<PageInput>("{}", JsonSerializerOptions.Web)!;
        Assert.Equal(1, input.Page);
        Assert.Equal(20, input.PageSize);
        Assert.Null(input.Sorting);
        Assert.Equal(0, input.GetOffset());
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(21_474_837, 100)]
    [InlineData(int.MaxValue, 20)]
    public void Invalid_or_overflowing_pages_fail_validation_before_querying(int page, int size)
    {
        var input = new PageInput { Page = page, PageSize = size };
        Assert.Throws<ValidationException>(() => input.GetOffset());
        Assert.False(Validator.TryValidateObject(input, new ValidationContext(input), null, true));
    }

    [Theory]
    [InlineData(21_474_836, 100, 2_147_483_500)]
    [InlineData(int.MaxValue, 1, 2_147_483_646)]
    public void Last_complete_page_has_a_safe_zero_based_offset(int page, int size, int expected)
    {
        var input = new PageInput { Page = page, PageSize = size };
        Assert.Equal(expected, input.GetOffset());
    }

    [Fact]
    public void A_list_without_a_sorting_allowlist_rejects_any_explicit_sort()
    {
        var input = new PageInput { Sorting = "Name" };
        var error = Assert.Throws<ValidationException>(() => input.GetOffset());
        Assert.Contains(nameof(PageInput.Sorting), error.ValidationResult.MemberNames);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("name")]
    [InlineData("Name invalid")]
    [InlineData("Name desc, Id")]
    [InlineData("Name; select 1")]
    [InlineData("Price")]
    public void Only_complete_sortings_declared_by_the_query_are_allowed(string sorting)
    {
        var input = new GetProductListInput { Sorting = sorting };
        Assert.Throws<ValidationException>(() => input.GetOffset());
        Assert.False(Validator.TryValidateObject(input, new ValidationContext(input), null, true));
    }

    [Fact]
    public void Named_query_and_result_use_only_the_published_json_fields()
    {
        var input = new GetProductListInput { Sorting = "Name desc" };
        Assert.Equal(0, input.GetOffset());
        var request = JsonSerializer.SerializeToElement(input, JsonSerializerOptions.Web);
        Assert.Equal(["page", "pageSize", "sorting"], request.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Name desc", request.GetProperty("sorting").GetString());

        var page = new PageResultDto<string>(3_000_000_000, ["Desk"]);
        var json = JsonSerializer.SerializeToElement(page, JsonSerializerOptions.Web);
        Assert.Equal(["items", "total"], json.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(3_000_000_000, json.GetProperty("total").GetInt64());
        Assert.Equal("Desk", Assert.Single(json.GetProperty("items").EnumerateArray()).GetString());
        var result = json.Deserialize<PageResultDto<string>>(JsonSerializerOptions.Web)!;
        Assert.Equal(3_000_000_000, result.Total);
        Assert.Equal("Desk", Assert.Single(result.Items));
    }

    private sealed class GetProductListInput : PageInput
    {
        public GetProductListInput()
        {
        }

        protected override IReadOnlyList<string> AllowedSortings
        {
            get { return ["Name", "Name desc"]; }
        }
    }
}
