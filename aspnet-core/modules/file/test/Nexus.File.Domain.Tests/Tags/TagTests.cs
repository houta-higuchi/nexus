using Nexus.File.Tags;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Tags;

public sealed class TagTests
{
    public TagTests()
    {
    }

    [Fact]
    public void Type_controls_whether_a_value_is_required_and_only_names_ignore_case()
    {
        var normal = new Tag(Guid.NewGuid(), "Reports", "Normal");
        Assert.Equal(Tag.Normalize("rEPORTS"), normal.NormalizedName);
        normal.ValidateValue(null);
        Assert.Throws<BusinessException>(() => normal.ValidateValue("x"));
        Assert.Throws<BusinessException>(() => normal.ValidateValue(""));
        var category = new Tag(Guid.NewGuid(), "Work", "Category");
        Assert.Throws<BusinessException>(() => category.ValidateValue(null));
        Assert.Throws<BusinessException>(() => category.ValidateValue(""));
        var first = new TagValue(Guid.NewGuid(), category, @"WO/2026\001");
        var second = new TagValue(Guid.NewGuid(), category, @"wo/2026\001");
        Assert.Equal(@"WO/2026\001", first.Value);
        Assert.NotEqual(first.Value, second.Value);
    }

    [Fact]
    public void A_file_link_cannot_relabel_a_value_with_another_category()
    {
        var origin = new Tag(Guid.NewGuid(), "Work", "Category");
        var other = new Tag(Guid.NewGuid(), "Barcode", "Category");
        var child = new TagValue(Guid.NewGuid(), origin, "x");
        Assert.Throws<BusinessException>(() => new FileTag(Guid.NewGuid(), Guid.NewGuid(), other, child));
    }
}
