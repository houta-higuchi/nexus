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

    [Theory]
    [InlineData("hidden", false)]
    [InlineData("masked", false)]
    [InlineData("plain", true)]
    public void Raw_queries_require_plain_visibility_and_each_independent_permission(string level, bool allowed)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var reads = new FieldPlan((_, _) => true, new()
        {
            ["cost"] = FieldRead.For("controlled", "plain", level, "Fixed"),
            ["name"] = FieldRead.For("ordinary", "plain")
        }, queries: [("name", "filter")]);
        var filters = new FieldPlan((org, _) => org == first, new(), queries: [("cost", "filter")]);
        var reports = new FieldPlan((org, _) => org == second, new(), queries: [("cost", "sort"), ("cost", "aggregate")]);
        var plan = reads.Union(filters).Union(reports);
        Assert.True(plan.CanQuery(first, Guid.Empty, "name", "filter"));
        Assert.Equal(allowed, plan.CanQuery(first, Guid.Empty, "cost", "filter"));
        Assert.False(plan.CanQuery(second, Guid.Empty, "cost", "filter"));
        foreach (var action in new[] { "sort", "aggregate", "group" })
        {
            Assert.False(plan.CanQuery(first, Guid.Empty, "cost", action));
            Assert.Equal(allowed, plan.CanQuery(second, Guid.Empty, "cost", action));
            Assert.False(plan.Intersect(reads).CanQuery(second, Guid.Empty, "cost", action));
        }
        Assert.False(plan.CanQuery(second, Guid.Empty, "cost", "unknown"));
    }

    [Theory]
    [InlineData("hidden", false)]
    [InlineData("masked", false)]
    [InlineData("plain", true)]
    public void Profit_cannot_reveal_cost_when_sales_are_visible(string mode, bool disclosed)
    {
        var actor = Guid.NewGuid();
        var use = ("Product", "Read", "List");
        var plan = new FieldPlan((_, _) => true, new()
        {
            ["cost"] = FieldRead.For("controlled", "plain", mode, "Fixed"),
            ["sales"] = FieldRead.For("ordinary", "plain"),
            ["profit"] = FieldRead.For("ordinary", "plain")
        });
        var rows = new RowAuthorization(actor, null, "List", new() { [use] = (_, _) => true },
            fields: new() { [use] = plan });
        Dictionary<string, object?> Project(params string[] sources) =>
            rows.Project(actor, null, use, Guid.Empty, Guid.Empty, new() { ["sales"] = 4000m, ["profit"] = 1000m },
                derived: new Dictionary<string, string[]> { ["profit"] = sources }).Fields;
        var report = Project("sales", "cost");
        Assert.Equal(4000m, report["sales"]);
        Assert.Equal(disclosed, report.ContainsKey("profit"));
        Assert.False(Project().ContainsKey("profit"));
        Assert.False(Project("unknown").ContainsKey("profit"));
        Assert.False(Project("profit").ContainsKey("profit"));
    }

    [Fact]
    public void Aliases_and_nested_outputs_only_reshape_protected_scalars_and_require_an_explicit_source()
    {
        var actor = Guid.NewGuid();
        var first = Guid.NewGuid();
        var use = ("Product", "Read", "List");
        var plan = new FieldPlan((org, _) => org == first, new()
        {
            ["cost"] = FieldRead.For("controlled", "plain", "plain")
        }).Union(new FieldPlan((_, _) => true, new()
        {
            ["sales"] = FieldRead.For("ordinary", "plain"),
            ["phone"] = FieldRead.For("sensitive", "plain", "masked", "Phone")
        }));
        var rows = new RowAuthorization(actor, null, "List", new() { [use] = (_, _) => true },
            fields: new() { [use] = plan });
        var values = new Dictionary<string, object?> { ["sales"] = 4000m, ["cost"] = 3000m, ["phone"] = "13812345678" };
        var aliases = new Dictionary<string, string>
        {
            ["price"] = "cost", ["details.amount"] = "cost", ["details.contact"] = "phone"
        };
        Dictionary<string, object?> Project(Guid org) =>
            rows.Project(actor, null, use, org, actor, values, aliases: aliases).Fields;

        var visible = Project(first);
        Assert.Equal(3000m, visible["price"]);
        Assert.Equal(3000m, Assert.IsType<Dictionary<string, object?>>(visible["details"])["amount"]);
        var restricted = Project(Guid.NewGuid());
        Assert.Equal(["details"], restricted.Keys);
        var details = Assert.IsType<Dictionary<string, object?>>(restricted["details"]);
        Assert.Equal(["contact"], details.Keys);
        Assert.Equal("138****5678", details["contact"]);
        aliases["price"] = "missing";
        Assert.Throws<Volo.Abp.Authorization.AbpAuthorizationException>(() => Project(first));
        Assert.Throws<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            rows.Project(actor, null, use, first, actor, new() { ["sales"] = new { cost = 3000m } }));
    }

    [Fact]
    public void Sorting_by_profit_requires_permission_on_the_output_and_every_source_in_that_row()
    {
        var actor = Guid.NewGuid();
        var first = Guid.NewGuid();
        var use = ("Product", "Read", "List");
        var plan = new FieldPlan((_, _) => true, new()
        {
            ["sales"] = FieldRead.For("ordinary", "plain"),
            ["profit"] = FieldRead.For("ordinary", "plain"),
            ["cost"] = FieldRead.For("controlled", "plain", "plain")
        }, queries: [("sales", "sort"), ("profit", "sort")]).Union(
            new FieldPlan((org, _) => org == first, new(), queries: [("cost", "sort")]));
        var rows = new RowAuthorization(actor, null, "List", new() { [use] = (_, _) => true },
            fields: new() { [use] = plan });
        var sources = new Dictionary<string, string[]> { ["profit"] = ["sales", "cost"] };
        Assert.True(rows.CanQuery(actor, null, use, first, actor, "profit", "sort", derived: sources));
        Assert.False(rows.CanQuery(actor, null, use, Guid.NewGuid(), actor, "profit", "sort", derived: sources));
        sources["profit"] = [];
        Assert.False(rows.CanQuery(actor, null, use, first, actor, "profit", "sort", derived: sources));
    }
}
