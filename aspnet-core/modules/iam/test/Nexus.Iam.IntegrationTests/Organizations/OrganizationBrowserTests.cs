using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Organizations;

public sealed class OrganizationBrowserTests
{
    public OrganizationBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Administrator_can_move_a_factory_change_secondary_membership_and_review_history()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["IAM.Organizations", "IAM.Users", "IAM.Audit"]));
        var page = await ProfileTests.EnterAsync(site);
        page.SetDefaultTimeout(60000);
        var modal = page.GetByRole(AriaRole.Dialog);
        var submit = modal.GetByRole(AriaRole.Button, new() { NameRegex = new System.Text.RegularExpressions.Regex(@"保\s*存") });

        async Task SaveAsync()
        {
            var response = await page.RunAndWaitForResponseAsync(
                () => submit.ClickAsync(),
                r => r.Url.Contains("/api/iam/organizations") && r.Request.Method is "POST" or "PUT");
            Assert.Equal(204, response.Status);
            await Expect(modal).ToHaveCountAsync(0, new() { Timeout = 30000 });
        }

        async Task CreateAsync(string name, string kind)
        {
            await page.GetByText("新增组织", new() { Exact = true }).ClickAsync();
            await modal.GetByPlaceholder("组织名称").FillAsync(name);
            await modal.GetByPlaceholder("例如工厂、部门或班组").FillAsync(kind);
            await SaveAsync();
            await Expect(page.GetByText(name, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30000 });
        }

        async Task ChooseAsync(int index, string label)
        {
            var field = modal.GetByRole(AriaRole.Combobox).Nth(index);
            await field.ClickAsync();
            await field.FillAsync(label);
            await field.PressAsync("Enter");
            if (index == 1) await modal.GetByText("组织任职 · admin").ClickAsync();
        }

        async Task<JsonElement> ReadAsync(string path)
        {
            var response = await page.Context.APIRequest.GetAsync(site.Home + "api/iam/" + path);
            Assert.Equal(200, response.Status);
            return JsonSerializer.Deserialize<JsonElement>(await response.TextAsync());
        }

        await page.GetByText("组织管理").First.ClickAsync();
        await CreateAsync("华东公司", "公司");
        await CreateAsync("南方工厂", "工厂");
        var factory = page.Locator("tr").Filter(new() { HasText = "南方工厂" });
        await factory.GetByText("移动组织").ClickAsync();
        await ChooseAsync(0, "华东公司");
        await SaveAsync();
        await page.ReloadAsync();
        await Expect(factory).ToBeVisibleAsync(new() { Timeout = 30000 });
        var tree = (await ReadAsync("organizations")).GetProperty("items").EnumerateArray().ToArray();
        var company = tree.Single(node => node.GetProperty("name").GetString() == "华东公司").GetProperty("id").GetString()!;
        var child = tree.Single(node => node.GetProperty("name").GetString() == "南方工厂");
        var factoryId = child.GetProperty("id").GetString()!;
        Assert.Equal(company, child.GetProperty("parentId").GetString());

        await page.GetByText("用户管理").First.ClickAsync();
        var assignments = page.Locator("tr").Filter(new() { HasText = "admin" }).GetByText("组织任职");
        await assignments.ClickAsync();
        await ChooseAsync(0, "华东公司");
        await ChooseAsync(1, "南方工厂");
        await SaveAsync();
        await page.ReloadAsync();
        await assignments.ClickAsync();
        await Expect(modal).ToContainTextAsync("华东公司", new() { Timeout = 30000 });
        await Expect(modal).ToContainTextAsync("南方工厂", new() { Timeout = 30000 });
        await modal.Locator(".ant-select-selection-item-remove").ClickAsync();
        await SaveAsync();
        var userId = (await ReadAsync("users?userName=admin")).GetProperty("items")[0].GetProperty("id").GetString()!;
        var membership = await ReadAsync("organizations/members/" + userId);
        Assert.Equal(company, membership.GetProperty("primaryId").GetString());
        Assert.Equal(company, Assert.Single(membership.GetProperty("organizationIds").EnumerateArray()).GetString());

        await page.GetByText("组织管理").First.ClickAsync();
        await factory.GetByText("停用组织").ClickAsync();
        await page.Locator(".ant-popconfirm .ant-btn-primary").ClickAsync();
        await Expect(factory).ToContainTextAsync("已停用", new() { Timeout = 30000 });
        await page.ReloadAsync();
        await Expect(factory).ToContainTextAsync("已停用", new() { Timeout = 30000 });
        var events = (await ReadAsync("audit")).EnumerateArray().ToArray();
        Assert.Contains(events, row => row.GetProperty("action").GetString() == "OrganizationMoved" &&
            row.GetProperty("after").GetString()!.Contains(company));
        Assert.Contains(events, row => row.GetProperty("action").GetString() == "UserMembershipChanged" &&
            row.GetProperty("target").GetString() == userId &&
            row.GetProperty("before").GetString()!.Contains(factoryId) &&
            !row.GetProperty("after").GetString()!.Contains(factoryId));
    }
}
