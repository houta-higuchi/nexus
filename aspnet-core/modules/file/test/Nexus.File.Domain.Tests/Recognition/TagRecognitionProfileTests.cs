using Nexus.File.Recognition;
using Nexus.File.Tags;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Recognition;

public sealed class TagRecognitionProfileTests
{
    public TagRecognitionProfileTests()
    {
    }

    [Theory]
    [InlineData("Single", false)]
    [InlineData("Multiple", true)]
    public void Barcode_definition_retains_value_policy_and_copies_examples(string cardinality, bool create)
    {
        var tag = new Tag(Guid.NewGuid(), "条码", "Category");
        string[] examples = ["SN001"];
        var definition = new TagRecognitionDefinition("成品序列号", ["Product SN"], ["物料"], examples,
            ["PK001"], "SN[0-9]{3}", cardinality, create, "Review", null);
        var profile = new TagRecognitionProfile(tag, definition, 0);
        examples[0] = "PK001";
        Assert.Equal(tag.Id, profile.Id);
        Assert.Equal(1, profile.Revision);
        Assert.Equal("SN001", Assert.Single(profile.Definition.PositiveExamples));
        Assert.Equal("PK001", Assert.Single(profile.Definition.NegativeExamples));
        Assert.Equal(cardinality, profile.Definition.Cardinality);
        Assert.Equal(create, profile.Definition.AllowNewValues);
    }

    [Theory]
    [InlineData("Category", "Unknown", false, "Review", "SN[0-9]{3}", "SN001", "PK001")]
    [InlineData("Category", "Multiple", false, "Replace", "SN[0-9]{3}", "SN001", "PK001")]
    [InlineData("Category", "Single", false, "Review", "SN[", "SN001", "PK001")]
    [InlineData("Category", "Single", false, "Review", "SN)|(?:PK", "SN001", "PK001")]
    [InlineData("Category", "Single", false, "Review", "SN[0-9]{3}", "BADSN001", "PK001")]
    [InlineData("Category", "Single", false, "Review", "SN[0-9]{3}", "SN001", "SN001")]
    [InlineData("Category", "Single", true, "Review", null, "SN001", "PK001")]
    [InlineData("Normal", "Single", true, "Review", null, "SN001", "PK001")]
    [InlineData("Normal", "Multiple", false, "Review", null, "SN001", "PK001")]
    [InlineData("Normal", "Single", false, "Review", "SN[0-9]{3}", "SN001", "PK001")]
    public void Invalid_profile_is_refused(string type, string cardinality, bool create, string policy,
        string? pattern, string positive, string negative)
    {
        var tag = new Tag(Guid.NewGuid(), "条码", type);
        var error = Assert.Throws<BusinessException>(() => new TagRecognitionProfile(tag,
            new TagRecognitionDefinition("成品序列号", [], [], [positive], [negative], pattern,
                cardinality, create, policy, null), 0));
        Assert.Equal("Nexus.File:InvalidRecognitionProfile", error.Code);
    }

    [Fact]
    public void Only_an_enabled_category_and_its_own_active_definition_can_be_a_scheme_target()
    {
        var category = new Tag(Guid.NewGuid(), "分类", "Category");
        var other = new Tag(Guid.NewGuid(), "其他", "Category");
        var normal = new Tag(Guid.NewGuid(), "普通", "Normal");
        var enabled = new TagRecognitionDefinition("成品", [], [], [], [], null, "Single", false, "Review", null, true);
        var profile = new TagRecognitionProfile(category, enabled, 0);
        Assert.Equal(category.Id, SchemeTarget.From(category, profile).TagId);
        Assert.Throws<BusinessException>(() => SchemeTarget.From(other, profile));
        Assert.Throws<BusinessException>(() => SchemeTarget.From(category, null));
        Assert.Throws<BusinessException>(() => SchemeTarget.From(normal, new TagRecognitionProfile(normal, enabled, 0)));
        category.Update(null, false);
        Assert.Throws<BusinessException>(() => SchemeTarget.From(category, profile));
        category.Update(null, true);
        profile.Revise(category, new TagRecognitionDefinition("成品", [], [], [], [], null, "Single", false, "Review", null), 1);
        Assert.Throws<BusinessException>(() => SchemeTarget.From(category, profile));
    }

    [Fact]
    public void Revision_and_active_tag_are_checked_before_replacing_a_definition()
    {
        var tag = new Tag(Guid.NewGuid(), "报告", "Normal");
        var first = new TagRecognitionDefinition("报告", [], [], [], [], null, "Single", false, "Review", null);
        var next = new TagRecognitionDefinition("报告二", [], [], [], [], null, "Single", false, "AddOnly", null);
        Assert.Throws<BusinessException>(() => new TagRecognitionProfile(tag, first, 1));
        var profile = new TagRecognitionProfile(tag, first, 0);
        profile.Revise(tag, next, 1);
        Assert.Equal("Nexus.File:RecognitionProfileConflict",
            Assert.Throws<BusinessException>(() => profile.Revise(tag, first, 1)).Code);
        Assert.Throws<BusinessException>(() => profile.Revise(new Tag(Guid.NewGuid(), "其他", "Normal"), first, 2));
        tag.Update(null, false);
        Assert.Throws<BusinessException>(() => profile.Revise(tag, first, 2));
        Assert.Equal(2, profile.Revision);
        Assert.Equal("报告二", profile.Definition.Meaning);
    }
}
