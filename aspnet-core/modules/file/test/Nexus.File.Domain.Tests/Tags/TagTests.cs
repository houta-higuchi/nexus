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

    [Fact]
    public void Identity_distinguishes_category_scope_and_original_case_without_inferring_a_factory()
    {
        var barcode = new Tag(Guid.NewGuid(), "Barcode", "Category");
        var work = new Tag(Guid.NewGuid(), "Work", "Category");
        var factory = Guid.NewGuid();
        var first = new TagValue(Guid.NewGuid(), barcode, "SN001", factory);
        Assert.Equal(first.Identity(), new TagValue(Guid.NewGuid(), barcode, "SN001", factory).Identity());
        Assert.NotEqual(first.Identity(), new TagValue(Guid.NewGuid(), work, "SN001", factory).Identity());
        Assert.NotEqual(first.Identity(), new TagValue(Guid.NewGuid(), barcode, "sn001", factory).Identity());
        Assert.NotEqual(first.Identity(), new TagValue(Guid.NewGuid(), barcode, "SN001", Guid.NewGuid()).Identity());
        Assert.NotEqual(first.Identity(), new TagValue(Guid.NewGuid(), barcode, "SN001").Identity());
        Assert.Throws<BusinessException>(() => new TagValue(Guid.NewGuid(), barcode, "SN001", Guid.Empty));
    }

    [Fact]
    public void A_category_cannot_be_reserved_to_merge_values_across_factories()
    {
        var barcode = new Tag(Guid.NewGuid(), "Barcode", "Category");
        var first = new TagValue(Guid.NewGuid(), barcode, "SN001", Guid.NewGuid());
        var second = new TagValue(Guid.NewGuid(), barcode, "SN001", Guid.NewGuid());
        Assert.NotEqual(first.ScopeId, second.ScopeId);
        Assert.Throws<BusinessException>(() => barcode.Reserve(Guid.NewGuid(), true));
        Assert.Throws<BusinessException>(() => barcode.Reserve(Guid.NewGuid(), false));
        Assert.Null(barcode.MergeTaskId);
    }
}
