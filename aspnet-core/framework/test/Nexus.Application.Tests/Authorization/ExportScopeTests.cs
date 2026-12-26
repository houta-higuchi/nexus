using Nexus.Application.Authorization;
using Xunit;

namespace Nexus.Application.Tests.Authorization;

public sealed class ExportScopeTests
{
    public ExportScopeTests()
    {
    }

    [Fact]
    public void Only_the_same_subject_and_purpose_can_cover_all_original_rows()
    {
        var user = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        ExportScope<string> Scope(Guid actor, Guid? account, string purpose, params string[] keys) =>
            new ExportScope<string>(actor, account, "Product.Export", "Product", purpose,
                keys.Select(key => (key, "name", (string?)null)));

        var original = Scope(user, tenant, "Download", "A", "B");
        Assert.True(Scope(user, tenant, "Download", "B", "C", "A").Covers(original));
        Assert.False(Scope(user, tenant, "Download", "B", "C").Covers(original));
        Assert.False(Scope(Guid.NewGuid(), tenant, "Download", "A", "B").Covers(original));
        Assert.False(Scope(user, null, "Download", "A", "B").Covers(original));
        Assert.False(Scope(user, tenant, "Preview", "A", "B").Covers(original));
    }

    [Fact]
    public void A_field_on_another_row_or_with_a_different_mask_cannot_cover_old_content()
    {
        var user = Guid.NewGuid();
        ExportScope<int> Scope(int row, string? mask) =>
            new ExportScope<int>(user, null, "Product.Export", "Product", "Download",
                [(1, "name", null), (2, "name", null), (row, "phone", mask)]);

        var masked = Scope(1, "Phone");
        Assert.True(Scope(1, null).Covers(masked));
        Assert.True(Scope(1, "Phone").Covers(masked));
        Assert.False(masked.Covers(Scope(1, null)));
        Assert.False(Scope(1, "Fixed").Covers(masked));
        Assert.False(Scope(2, null).Covers(masked));
    }

    [Fact]
    public void Export_projection_records_actual_masks_including_nulls_and_excludes_hidden_cells()
    {
        var user = Guid.NewGuid();
        var plan = new FieldPlan((_, _) => true, new()
        {
            ["phone"] = FieldRead.For("sensitive", "plain", "masked", "Phone"),
            ["name"] = FieldRead.For("ordinary", "plain")
        }, exportable: ["name", "phone"]);
        var use = ("Product", "Export", "Download");
        var rows = new RowAuthorization(user, null, "Product.Export", new() { [use] = (_, _) => true },
            fields: new() { [use] = plan });
        var masks = new Dictionary<string, string?>();
        var (values, _) = rows.Project(user, null, use, Guid.NewGuid(), user,
            new() { ["phone"] = null, ["name"] = "A", ["secret"] = "secret" }, exportMasks: masks);
        Assert.Equal(["phone", "name"], values.Keys);
        Assert.Equal("Phone", masks["phone"]);
        Assert.Null(masks["name"]);
        Assert.DoesNotContain("secret", masks.Keys);
    }
}
