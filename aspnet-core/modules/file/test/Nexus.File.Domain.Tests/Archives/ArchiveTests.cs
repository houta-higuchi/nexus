using Nexus.File.Tags;
using Nexus.File.Archives;
using Xunit;

namespace Nexus.File.Domain.Tests.Archives;

public sealed class ArchiveTests
{
    public ArchiveTests()
    {
    }

    [Fact]
    public void Ordered_tags_must_all_match_and_only_one_category_may_expand()
    {
        var normal = Guid.NewGuid();
        var barcode = Guid.NewGuid();
        var work = Guid.NewGuid();
        var tags = new Dictionary<Guid, string[]> { [barcode] = ["12345678"] };
        Assert.Empty(ArchiveMatch.Compute([normal, barcode], tags).Paths);
        tags[normal] = ["生产文件"];
        Assert.Equal(new[] { "生产文件", "12345678" }, Assert.Single(ArchiveMatch.Compute([normal, barcode], tags).Paths));
        tags[barcode] = ["ABC", "abc"];
        tags[work] = ["WO/1", "WO_1"];
        var match = ArchiveMatch.Compute([normal, barcode], tags);
        Assert.Equal(["ABC", "abc"], match.Paths.Select(p => p[1]));
        var conflict = ArchiveMatch.Compute([normal, work, barcode], tags);
        Assert.Empty(conflict.Paths);
        Assert.Equal("MultipleCategories", conflict.Error);
        Assert.Null(ArchiveMatch.Compute([work, barcode, Guid.NewGuid()], tags).Error);
        var original = @"WO/2026\001%2F";
        tags[work] = [original];
        var segment = Assert.Single(Assert.Single(ArchiveMatch.Compute([work], tags).Paths));
        Assert.Equal("WO%2F2026%5C001%252F", segment);
        Assert.Equal(original, ArchiveMatch.Decode(segment));
        Assert.NotEqual("WO_1", ArchiveMatch.Encode("WO/1"));
    }

    [Fact]
    public void Scope_layers_must_be_unambiguous_even_when_the_other_factory_uses_a_different_file()
    {
        var barcode = new Tag(Guid.NewGuid(), "Barcode", "Category");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var value = new TagValue(Guid.NewGuid(), barcode, "SN/001", first);
        var layers = new Dictionary<Guid, string> { [first] = "工厂/A", [second] = "工厂/B" };
        Assert.Equal(["工厂%2FA", "SN%2F001"], Assert.Single(ArchiveMatch.ForScope(value, layers).Paths));
        layers[second] = "工厂/A";
        var conflict = ArchiveMatch.ForScope(value, layers);
        Assert.Equal("ScopeConflict", conflict.Error);
        Assert.Empty(conflict.Paths);
        layers.Remove(first);
        Assert.Empty(ArchiveMatch.ForScope(value, layers).Paths);
        Assert.Empty(ArchiveMatch.ForScope(new TagValue(Guid.NewGuid(), barcode, "SN/001"), layers).Paths);
    }
}
