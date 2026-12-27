using Nexus.File.Recognition;
using Volo.Abp;
using Xunit;

namespace Nexus.File.Domain.Tests.Recognition;

public sealed class FilenameConditionsTests
{
    public FilenameConditionsTests()
    {
    }

    [Theory]
    [InlineData("WO001_出厂_检测报告.pdf", "Applicable")]
    [InlineData("WO001_复检_检测报告.pdf", "Applicable")]
    [InlineData("WO001_出厂_检测报告_空白模板.pdf", "Excluded")]
    [InlineData("空白模板", "Excluded")]
    [InlineData("复检_检测报告.pdf", "RequiredMissing")]
    [InlineData("WO001_出厂.pdf", "RequiredMissing")]
    [InlineData("WO001_检测报告.pdf", "AlternativeMissing")]
    public void Exclusions_take_precedence_over_required_and_alternative_matches(string name, string reason)
    {
        var conditions = new FilenameConditions(["^WO", "检测报告"], ["出厂", "复检"], ["空白模板"]);
        Assert.Equal(reason, conditions.Evaluate(name));
    }

    [Fact]
    public void Excessive_or_unsupported_patterns_stop_before_preview()
    {
        void Reject(string pattern)
        {
            var ex = Assert.Throws<BusinessException>(() => new FilenameConditions([], [], [pattern]));
            Assert.Equal("Nexus.File:InvalidSchemeDraft", ex.Code);
        }
        Reject(new string('x', 257));
        Reject(@"(WO)\1");
        Reject("X*");
        Reject("a{200000}");
        Assert.Throws<BusinessException>(() =>
            new FilenameConditions(Enumerable.Repeat("x", 16).ToArray(), ["y"], []));
        var conditions = new FilenameConditions([], [], []);
        Assert.Throws<BusinessException>(() => conditions.Evaluate(new string('x', 1025)));
    }
}
