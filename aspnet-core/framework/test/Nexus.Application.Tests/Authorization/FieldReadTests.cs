using Nexus.Application.Authorization;
using Xunit;

namespace Nexus.Application.Tests.Authorization;

public sealed class FieldReadTests
{
    public FieldReadTests()
    {
    }

    [Fact]
    public void Mask_description_uses_the_same_project_membership_as_the_projection()
    {
        var project = Guid.NewGuid();
        var org = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var plan = new FieldPlan((_, _, id, member) => id == project && member, new()
        {
            ["phone"] = FieldRead.For("sensitive", "plain", "masked", "Phone")
        });
        Assert.True(plan.IsMasked(org, owner, "phone", (project, true)));
        Assert.False(plan.IsMasked(org, owner, "phone", (project, false)));
        Assert.Equal("138****5678", plan.Project(org, owner, new() { ["phone"] = "13812345678" }, (project, true))["phone"]);
    }

    [Fact]
    public void Only_matching_assignments_contribute_and_only_ordinary_fields_inherit()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var supervisor = new FieldPlan((org, _) => org == first, new()
        {
            ["name"] = FieldRead.For("ordinary", "plain"),
            ["address"] = FieldRead.For("ordinary", "hidden"),
            ["cost"] = FieldRead.For("controlled", "plain", "plain"),
            ["phone"] = FieldRead.For("sensitive", "plain"),
            ["key"] = FieldRead.For("protected", "plain", "plain")
        });
        var employee = new FieldPlan((org, _) => org == second, new()
        {
            ["name"] = FieldRead.For("ordinary", "plain"),
            ["cost"] = FieldRead.For("controlled", "plain")
        });
        var plan = supervisor.Union(employee);
        var raw = new Dictionary<string, object?>
        {
            ["name"] = "商品", ["address"] = "内部", ["cost"] = 3000m,
            ["phone"] = "13812345678", ["key"] = "secret", ["other"] = 1
        };
        var a = plan.Project(first, Guid.Empty, raw);
        Assert.Equal(["name", "cost"], a.Keys);
        Assert.Equal(3000m, a["cost"]);
        Assert.Equal(["name"], plan.Project(second, Guid.Empty, raw).Keys);
        Assert.Empty(plan.Project(Guid.NewGuid(), Guid.Empty, raw));
    }

    [Fact]
    public void Highest_grant_wins_but_an_intersection_or_ceiling_limits_plain_and_masks_never_combine()
    {
        static FieldPlan Grant(string mode, string? mask = null, string ceiling = "plain") =>
            new FieldPlan((_, _) => true, new() { ["v"] = FieldRead.For("sensitive", ceiling, mode, mask) });
        static object? Show(FieldPlan plan, object? value) =>
            plan.Project(Guid.Empty, Guid.Empty, new() { ["v"] = value }).GetValueOrDefault("v", "omitted");

        var phone = Grant("masked", "Phone");
        var plain = Grant("plain");
        var hidden = Grant("hidden");
        const string number = "13812345678";
        Assert.Equal("138****5678", Show(hidden.Union(phone), number));
        Assert.Equal(number, Show(phone.Union(plain), number));
        Assert.Equal("138****5678", Show(phone.Intersect(plain), number));
        Assert.Equal("138****5678", Show(Grant("plain", "Phone", "masked"), number));
        Assert.Equal("omitted", Show(plain.Intersect(hidden), number));
        Assert.Equal("omitted", Show(phone.Union(Grant("masked", "Fixed")).Union(phone), number));
        Assert.Equal("omitted", Show(Grant("masked", "Unknown"), number));
        Assert.Equal("omitted", Show(phone, 3000));
        Assert.Null(Show(phone, null));
        Assert.Equal("****", Show(phone, "123"));
        Assert.Equal("a***@example.org", Show(Grant("masked", "Email"), "alice@example.org"));
        Assert.Equal("110***********5678", Show(Grant("masked", "IdCard"), "110101199001015678"));
        Assert.Equal("****6789", Show(Grant("masked", "BankCard"), "1234567890126789"));
        Assert.Equal("张**", Show(Grant("masked", "Name"), "张三丰"));
        Assert.Equal("****", Show(Grant("masked", "Fixed"), number));
    }

    [Fact]
    public void Export_combines_permissions_for_the_current_record_and_never_exceeds_read_access()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var project = Guid.NewGuid();
        var publicFields = new FieldPlan((_, _) => true, new()
        {
            ["name"] = FieldRead.For("ordinary", "plain"),
            ["cost"] = FieldRead.For("controlled", "plain", "plain")
        }, exportable: ["name", "phone", "secret"]);
        var manager = new FieldPlan((org, _, id, member) => org == first && id == project && member, new()
        {
            ["phone"] = FieldRead.For("sensitive", "masked", "plain", "Phone")
        }, exportable: ["cost"]);
        var plan = publicFields.Union(manager);
        var raw = new Dictionary<string, object?>
        {
            ["name"] = "商品", ["cost"] = 3000m, ["phone"] = "13812345678", ["secret"] = "凭据"
        };
        var a = plan.Export(first, Guid.Empty, raw, (project, true));
        Assert.Equal(["name", "cost", "phone"], a.Keys);
        Assert.Equal("138****5678", a["phone"]);
        Assert.Equal(["name"], plan.Export(second, Guid.Empty, raw, (project, true)).Keys);
        Assert.Equal(["name"], plan.Export(first, Guid.Empty, raw, (project, false)).Keys);
        Assert.Equal(["name"], plan.Intersect(publicFields).Export(first, Guid.Empty, raw, (project, true)).Keys);
    }

    [Theory]
    [InlineData("hidden", true, false)]
    [InlineData("masked", true, false)]
    [InlineData("plain", false, false)]
    [InlineData("plain", true, true)]
    public void Derived_exports_require_plain_and_exportable_sources(string mode, bool allowSource, bool included)
    {
        var actor = Guid.NewGuid();
        var use = ("Product", "Export", "Download");
        var plan = new FieldPlan((_, _) => true, new()
        {
            ["phone"] = FieldRead.For("sensitive", "plain", mode, "Phone"),
            ["prefix"] = FieldRead.For("ordinary", "plain")
        }, exportable: allowSource ? ["phone", "prefix"] : ["prefix"]);
        var rows = new RowAuthorization(actor, null, "Download", new() { [use] = (_, _) => true },
            fields: new() { [use] = plan });
        var (fields, _) = rows.Project(actor, null, use, Guid.Empty, Guid.Empty, new() { ["prefix"] = "1381234" },
            derived: new Dictionary<string, string[]> { ["prefix"] = ["phone"] });
        Assert.Equal(included, fields.ContainsKey("prefix"));
    }

    [Fact]
    public void Protocol_field_access_reports_the_effective_limit_and_only_applicable_masks()
    {
        Assert.Equal(("masked", "Phone"), FieldRead.For("sensitive", "masked", "plain", "Phone").Describe());
        Assert.Equal(("plain", (string?)null), FieldRead.For("ordinary", "plain", null, "Phone").Describe());
        Assert.Equal(("hidden", (string?)null), FieldRead.For("sensitive", "plain", null, "Phone").Describe());
        Assert.Equal(("hidden", (string?)null), FieldRead.For("protected", "plain", "plain").Describe());
    }
}
